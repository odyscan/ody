namespace Odyssey.Reporting.Changelogs;

internal static partial class ChangelogClassifier
{
    private readonly record struct Line(string Text, int Indent);

    /// <summary>
    /// A label bullet (<c>- Breaking:</c>) and its indent: the lines indented deeper are its items. An unknown
    /// label carries the section it sits in.
    /// </summary>
    private readonly record struct LabelBullet(ChangeCategory Section, int Indent);

    /// <summary>The section a line sits in: the heading above it, or the label bullet it is indented under.</summary>
    private sealed class SectionTracker
    {
        private readonly Stack<LabelBullet> _openLabels = new();
        private ChangeCategory _section = ChangeCategory.Unrecognized;
        private int _sectionDepth;

        /// <summary>Closes every label. An unknown heading deeper than the section only subdivides it.</summary>
        public void EnterHeading(ChangeCategory headingSection, int depth)
        {
            var isSubdivision = headingSection is ChangeCategory.Unrecognized && depth > _sectionDepth;
            if (!isSubdivision)
            {
                _section = headingSection;
                _sectionDepth = depth;
            }

            _openLabels.Clear();
        }

        /// <summary>Whether the heading last entered sits in a section of breaking changes.</summary>
        public bool IsBreaking => _section is ChangeCategory.BreakingChanges;

        /// <summary>Whether a heading at <paramref name="depth"/> would subdivide a section of breaking changes.</summary>
        public bool IsBreakingAbove(int depth) => IsBreaking && depth > _sectionDepth;

        /// <summary>Closes the labels a line at <paramref name="indent"/> is not under and gives its section.</summary>
        public ChangeCategory SectionAt(int indent)
        {
            while (_openLabels.TryPeek(out var open) && indent <= open.Indent)
            {
                _openLabels.Pop();
            }

            return _openLabels.TryPeek(out var enclosing) ? enclosing.Section : _section;
        }

        /// <summary>Opens a label bullet: the lines indented deeper than it take its section.</summary>
        public void OpenLabel(ChangeCategory section, int indent) => _openLabels.Push(new LabelBullet(section, indent));
    }

    /// <summary>
    /// The subheadings of the open breaking section. They are its entries when it has no list, only paragraphs under
    /// them, as in a release announcement.
    /// </summary>
    private sealed class BreakingSubheadings(Accumulator accumulator)
    {
        private readonly List<string> _described = [];
        private string _open = string.Empty;
        private bool _hasEntries;

        /// <summary>Opens a subheading of the breaking section, or a new section when <paramref name="isSubheading"/> is false.</summary>
        public void Enter(string text, bool isSubheading)
        {
            if (!isSubheading)
            {
                Close();
            }

            _open = isSubheading ? text : string.Empty;
        }

        public void HasEntries() => _hasEntries = true;

        public void HasText()
        {
            if (_open.Length > 0)
            {
                _described.Add(_open);
                _open = string.Empty;
            }
        }

        public void Close()
        {
            foreach (var text in _hasEntries ? [] : _described)
            {
                accumulator.Scan();
                accumulator.Add(ChangeCategory.BreakingChanges, ExtractSentence(text), Signal.Section);
            }

            _described.Clear();
            _hasEntries = false;
        }
    }

    private enum ChangeCategory
    {
        /// <summary>No heading, or one this classifier does not know, so the fallback signals apply.</summary>
        Unrecognized,

        /// <summary>A known heading that adds nothing, such as <c>### Fixed</c>.</summary>
        Silent,
        NewFeatures,
        Deprecations,
        BreakingChanges,
        MigrationSteps
    }

    private enum Signal
    {
        Section,
        BreakingMarker,
        Imperative,
        Verb,
        Conventional,
        Label,
        BareVerb
    }

    /// <summary>
    /// Holds the entries and the counts together, so a line counts as classified exactly when it lands in
    /// a bucket.
    /// </summary>
    private sealed class Accumulator
    {
        private readonly Dictionary<ChangeCategory, List<string>> _entries = new()
        {
            [ChangeCategory.BreakingChanges] = [],
            [ChangeCategory.Deprecations] = [],
            [ChangeCategory.NewFeatures] = [],
            [ChangeCategory.MigrationSteps] = []
        };

        private readonly Dictionary<Signal, int> _signals = [];

        private int _linesScanned;
        private int _linesClassified;

        public void Scan() => _linesScanned++;

        public void Add(ChangeCategory category, string entry, Signal signal)
        {
            if (!_entries.TryGetValue(category, out var bucket))
            {
                return;
            }

            bucket.Add(entry);
            _linesClassified++;
            _signals[signal] = _signals.GetValueOrDefault(signal) + 1;
        }

        public ChangelogClassification ToClassification() => new(
            EntriesOf(ChangeCategory.BreakingChanges),
            EntriesOf(ChangeCategory.Deprecations),
            EntriesOf(ChangeCategory.NewFeatures),
            EntriesOf(ChangeCategory.MigrationSteps),
            new ChangelogSignalCounts(
                LinesScanned: _linesScanned,
                LinesClassified: _linesClassified,
                Section: CountOf(Signal.Section),
                BreakingMarker: CountOf(Signal.BreakingMarker),
                Imperative: CountOf(Signal.Imperative),
                Verb: CountOf(Signal.Verb),
                Conventional: CountOf(Signal.Conventional),
                Label: CountOf(Signal.Label),
                BareVerb: CountOf(Signal.BareVerb)));

        private string[] EntriesOf(ChangeCategory category) => [.. _entries[category].Distinct()];

        private int CountOf(Signal signal) => _signals.GetValueOrDefault(signal);
    }
}
