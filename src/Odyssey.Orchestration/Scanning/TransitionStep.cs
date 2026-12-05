using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// What recording one delta does besides storing rows: enrich <c>NewTransition</c>, the transition it creates
/// (null when already recorded), or say that a directed delta moved from <c>RepeatedFrom</c> again.
/// </summary>
internal sealed record TransitionStep(VersionDelta Delta, VersionTransition? NewTransition, IntegrationVersion? RepeatedFrom);
