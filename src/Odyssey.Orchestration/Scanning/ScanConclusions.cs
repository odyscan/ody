using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// What the scan concluded about versions the store already holds. <c>Restatements</c> holds restated metadata,
/// removals and recovered notes in one list, written after the rows commit, which may fail without losing the
/// scan. <c>Unheld</c> are the candidates no row holds, for <see cref="RunVersionCatchUp"/>.
/// </summary>
internal sealed record ScanConclusions(
    IReadOnlyList<VersionRestatement> Restatements,
    IReadOnlyDictionary<string, RegistryStanding> Standing,
    IReadOnlyList<VersionInfo> Unheld,
    int NotesRecovered,
    int NotesUpgraded);
