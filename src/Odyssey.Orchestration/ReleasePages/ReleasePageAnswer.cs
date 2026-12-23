namespace Odyssey.Orchestration.ReleasePages;

/// <summary>What a page request came to: the page, or null and whether a later request may still get it.</summary>
internal sealed record ReleasePageAnswer(ReleasePage? Page, bool MayAnswerLater)
{
    public static ReleasePageAnswer Nothing { get; } = new(null, MayAnswerLater: false);

    public static ReleasePageAnswer NotNow { get; } = new(null, MayAnswerLater: true);
}
