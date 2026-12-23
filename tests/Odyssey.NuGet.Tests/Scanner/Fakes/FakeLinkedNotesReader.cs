using Odyssey.Abstractions.Scanner;

namespace Odyssey.NuGet.Scanner.Tests.Fakes;

/// <summary>Answers every link with <paramref name="linked"/>, and keeps what it was asked.</summary>
internal sealed class FakeLinkedNotesReader(LinkedNotes? linked = null) : ILinkedNotesReader
{
    public List<(string Notes, string Version)> Asked { get; } = [];

    public Task<LinkedNotes?> ReadAsync(string notes, string version, CancellationToken cancellationToken)
    {
        Asked.Add((notes, version));
        return Task.FromResult(linked);
    }
}
