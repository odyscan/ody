using System.Text.RegularExpressions;

namespace Odyssey.Reporting.Changelogs;

/// <summary>
/// Sorts changelog lines into report categories by structure only: the section header above a line, an
/// explicit marker, the verb that opens it, or a conventional-commit prefix. A keyword elsewhere in the
/// prose never counts, so a shape none of these know is classified as nothing.
/// </summary>
internal static partial class ChangelogClassifier
{
    /// <summary>Classifies every line of each changelog document.</summary>
    /// <param name="documents">
    /// Changelog texts, one per source. Section state never crosses documents: a trailing
    /// <c>### Removed</c> in one would otherwise claim the next one's first lines and force the report to
    /// Critical.
    /// </param>
    public static ChangelogClassification Classify(IEnumerable<string> documents)
    {
        var accumulator = new Accumulator();

        foreach (var document in documents.Where(document => !string.IsNullOrWhiteSpace(document)))
        {
            ClassifyDocument(document, accumulator);
        }

        return accumulator.ToClassification();
    }

    /// <summary>
    /// The items of the first of one version's notes that has any, since the rest repeat them in their own
    /// spelling. When it lists no breaking change, those come from the next notes that do, but not from the last
    /// <paramref name="weakNotes"/>. The signals count every notes read, so a source that stops matching shows.
    /// </summary>
    public static ChangelogClassification ClassifyVersion(IReadOnlyList<string> notes, int weakNotes = 0)
    {
        var signals = default(ChangelogSignalCounts);
        ChangelogClassification? version = null;
        for (var i = 0; i < notes.Count; i++)
        {
            if (version is not null && i >= notes.Count - weakNotes)
            {
                break;
            }

            var read = Classify([notes[i]]);
            signals += read.Signals;
            if (read.Signals.LinesClassified == 0)
            {
                continue;
            }

            version ??= read;
            if (read.BreakingChanges.Length > 0)
            {
                version = version with { BreakingChanges = read.BreakingChanges };
                break;
            }
        }

        return (version ?? ChangelogClassification.Empty) with { Signals = signals };
    }

    private static void ClassifyDocument(string document, Accumulator accumulator)
    {
        var sections = new SectionTracker();
        var subheadings = new BreakingSubheadings(accumulator);
        var lines = LinesOutsideCodeFences(TrimmedLines(document)).ToArray();
        var bareEntryList = OpensABareEntryList(lines);

        foreach (var (line, indent) in lines)
        {
            if (HeadingRegex().Match(line) is { Success: true } heading)
            {
                var text = heading.Groups["text"].Value;
                var depth = heading.Groups["hashes"].Length;
                var named = sections.IsBreakingAbove(depth) && DescribesABreak(text) ? ChangeCategory.Unrecognized : SectionOf(text);
                sections.EnterHeading(named, depth);
                subheadings.Enter(text, isSubheading: named is ChangeCategory.Unrecognized && sections.IsBreaking);
                continue;
            }

            if (CodeFenceRegex().IsMatch(line))
            {
                subheadings.HasText();
                continue;
            }

            var lineSection = sections.SectionAt(indent);
            if (LabelBulletRegex().Match(line) is { Success: true } labelBullet)
            {
                var label = SectionOf(labelBullet.Groups["label"].Value);
                sections.OpenLabel(label is ChangeCategory.Unrecognized ? lineSection : label, indent);
                subheadings.HasEntries();
                continue;
            }

            accumulator.Scan();
            var isEntry = ListItemRegex().IsMatch(line);
            if (ClassifyEntry(line, lineSection, bareEntryList) is (var category, var signal))
            {
                accumulator.Add(category, ExtractSentence(line), signal);
                isEntry |= category is ChangeCategory.BreakingChanges;
            }

            if (isEntry)
            {
                subheadings.HasEntries();
            }
            else
            {
                subheadings.HasText();
            }
        }

        subheadings.Close();
    }

    /// <summary>
    /// The first signal that matches claims the line. <see langword="null"/> when none does, or when a
    /// known section drops the line. Letting two signals fire put one bullet in two categories.
    /// </summary>
    private static (ChangeCategory Category, Signal Signal)? ClassifyEntry(
        string line, ChangeCategory section, bool bareEntryList)
    {
        var conventional = CategoryOfConventionalPrefix(line);
        var labelled = LabelledEntryRegex().Match(line);
        var label = labelled.Success
            ? SectionOf(labelled.Groups["label"].Value)
            : ChangeCategory.Unrecognized;

        if (BreakingMarkerRegex().IsMatch(line))
        {
            return (ChangeCategory.BreakingChanges, Signal.BreakingMarker);
        }

        if (conventional is ChangeCategory.BreakingChanges)
        {
            return (ChangeCategory.BreakingChanges, Signal.Conventional);
        }

        if (IsInstruction(line, section))
        {
            return (ChangeCategory.MigrationSteps, Signal.Imperative);
        }

        if (section is not ChangeCategory.Unrecognized)
        {
            return ListItemRegex().IsMatch(line) ? (section, Signal.Section) : null;
        }

        if (label is not ChangeCategory.Unrecognized)
        {
            return (DeclaredBreakUnder(label, line) ?? label, Signal.Label);
        }

        if (VerbPositionRegex().Match(line) is { Success: true } verb)
        {
            return (CategoryOfVerbEntry(line, verb.Groups["verb"]), labelled.Success ? Signal.Label : Signal.Verb);
        }

        if (bareEntryList && BareEntryVerbRegex().Match(line) is { Success: true } bareVerb)
        {
            return (CategoryOfVerbEntry(line, bareVerb.Groups["verb"]), Signal.BareVerb);
        }

        return conventional is { } category ? (category, Signal.Conventional) : null;
    }

    /// <summary>An instruction listed in a breaking section is that section's entry, not a migration step.</summary>
    private static bool IsInstruction(string line, ChangeCategory section) =>
        ImperativeRegex().IsMatch(line)
        && !(section is ChangeCategory.BreakingChanges && ListItemRegex().IsMatch(line));

    /// <summary>The non-blank lines, trimmed. The indent is kept to tell which items sit under a label.</summary>
    private static Line[] TrimmedLines(string document) =>
    [
        .. document.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => new Line(line.Trim(), line.Length - line.TrimStart().Length))
            .Where(line => line.Text.Length > 0)
    ];

    /// <summary>
    /// Skips what fenced blocks hold, and keeps the fence that opens one. It is quoted material: a "# Heading" in one
    /// is sample text, and a "- removed line" in a diff is somebody else's patch.
    /// </summary>
    private static IEnumerable<Line> LinesOutsideCodeFences(Line[] lines)
    {
        var insideCodeFence = false;

        foreach (var line in lines)
        {
            if (CodeFenceRegex().IsMatch(line.Text))
            {
                insideCodeFence = !insideCodeFence;
                if (insideCodeFence)
                {
                    yield return line;
                }
            }
            else if (!insideCodeFence)
            {
                yield return line;
            }
        }
    }

    /// <summary>
    /// Breaking changes when a silencing label opens a line whose verb declares one
    /// (<c>* Fixed - Removed the old API</c>). Otherwise <see langword="null"/>, and the label decides. Only
    /// breaking verbs get through, or every <c>Fix - Added a null check</c> would become a new feature.
    /// </summary>
    private static ChangeCategory? DeclaredBreakUnder(ChangeCategory label, string line)
    {
        if (label is not ChangeCategory.Silent
            || VerbPositionRegex().Match(line) is not { Success: true } verb
            || CategoryOfVerbEntry(line, verb.Groups["verb"]) is not ChangeCategory.BreakingChanges)
        {
            return null;
        }

        return ChangeCategory.BreakingChanges;
    }

    /// <summary>
    /// Whether any line opens a release by itself. That shows the document is a list of entries rather
    /// than prose about them, so the list marker becomes optional and present-tense verbs count.
    /// </summary>
    private static bool OpensABareEntryList(Line[] lines) =>
        lines.Any(line => BareReleaseLineRegex().IsMatch(line.Text));

    /// <summary>
    /// Whether a heading inside a breaking section says what broke ("Removed the foo option") rather than opening a
    /// section of its own ("Added", "Bug Fixes", "Migrating from 5").
    /// </summary>
    private static bool DescribesABreak(string headingText) =>
        SectionOf(headingText) is not ChangeCategory.MigrationSteps
        && FirstWordRegex().Count(headingText) > MaxSectionNameWords;

    private static ChangeCategory SectionOf(string headingText) =>
        FirstWordRegex().Match(headingText).Value.ToLowerInvariant() switch
        {
            _ when BreakingHeadingRegex().IsMatch(headingText) => ChangeCategory.BreakingChanges,
            "new" when NewContributorsRegex().IsMatch(headingText) => ChangeCategory.Silent,
            "added" or "features" or "feature" or "new" => ChangeCategory.NewFeatures,
            "deprecated" or "deprecations" or "deprecation" => ChangeCategory.Deprecations,
            "removed" or "deleted" or "breaking" => ChangeCategory.BreakingChanges,
            "major" when MajorChangesRegex().IsMatch(headingText) => ChangeCategory.BreakingChanges,
            "migration" or "migrating" or "upgrading" or "upgrade" => ChangeCategory.MigrationSteps,
            "changed" or "fixed" or "fixes" or "fix" or "bug" or "security" => ChangeCategory.Silent,
            _ when ImperativeRegex().IsMatch(headingText) => ChangeCategory.MigrationSteps,
            _ => ChangeCategory.Unrecognized
        };

    private static ChangeCategory CategoryOfVerbEntry(string line, Group verb)
    {
        var category = CategoryOfVerb(verb.Value);
        return category is ChangeCategory.BreakingChanges
            && line.Length <= MaxFileRemovalLength
            && OnlyFilesOutsideTheApiRegex().IsMatch(line[(verb.Index + verb.Length)..])
                ? ChangeCategory.Silent
                : category;
    }

    /// <summary>
    /// Every verb the patterns match is listed, so a verb added to a pattern but not here files nowhere
    /// instead of under some default.
    /// </summary>
    private static ChangeCategory CategoryOfVerb(string verb) =>
        verb.ToLowerInvariant().TrimEnd('s') switch
        {
            "added" or "add" or "new"
                or "introduced" or "introduce"
                or "implemented" or "implement" => ChangeCategory.NewFeatures,
            "removed" or "remove" or "dropped" or "drop" => ChangeCategory.BreakingChanges,
            "deprecated" or "deprecate"
                or "obsoleted" or "obsolete" => ChangeCategory.Deprecations,
            _ => ChangeCategory.Unrecognized
        };

    private static ChangeCategory? CategoryOfConventionalPrefix(string line)
    {
        var prefix = ConventionalPrefixRegex().Match(line);
        if (!prefix.Success)
        {
            return null;
        }

        if (prefix.Groups["bang"].Success)
        {
            return ChangeCategory.BreakingChanges;
        }

        return string.Equals(prefix.Groups["type"].Value, "feat", StringComparison.OrdinalIgnoreCase)
            ? ChangeCategory.NewFeatures
            : null;
    }

    /// <summary>
    /// Drops the list marker, since the report writes its own, and trims the rest down to its first sentence,
    /// or to a bounded prefix when it has none. A sentence ends at a full stop and a space, so a URL or a
    /// version number is not cut.
    /// </summary>
    private static string ExtractSentence(string line)
    {
        const int maxLength = 200;

        var text = line[ListItemRegex().Match(line).Length..];
        var sentenceEnd = text.IndexOf(". ", StringComparison.Ordinal);
        if (sentenceEnd > 0 && sentenceEnd < maxLength)
        {
            return text[..(sentenceEnd + 1)];
        }

        return text.Length > maxLength ? string.Concat(text.AsSpan(0, maxLength), "...") : text;
    }
}
