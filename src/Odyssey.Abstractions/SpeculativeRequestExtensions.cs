namespace Odyssey.Abstractions;

/// <summary>
/// Marks a request the engine sends early and cancels once another answer makes it moot, such as other
/// spellings of a changelog file name. Lets a recorder tell that cancel apart from a real one.
/// </summary>
public static class SpeculativeRequestExtensions
{
    private static readonly HttpRequestOptionsKey<bool> SpeculativeOption = new("Odyssey.Speculative");

    extension(HttpRequestMessage request)
    {
        /// <summary>Marks this request as one the engine may cancel once it no longer needs the answer.</summary>
        /// <returns>The same request, so it can be marked inline.</returns>
        public HttpRequestMessage AsSpeculative()
        {
            request.Options.Set(SpeculativeOption, true);
            return request;
        }

        public bool IsSpeculative => request.Options.TryGetValue(SpeculativeOption, out var speculative) && speculative;
    }
}
