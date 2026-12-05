namespace Odyssey.Npm.Discovery;

internal static class NpmPackageIdParser
{
    /// <summary>
    /// The index of the <c>@</c> before the version in <c>react@18.0.0</c> or <c>@scope/pkg@1.0.0</c>, or -1.
    /// </summary>
    internal static int FindVersionAt(string key)
    {
        if (key.StartsWith('@'))
        {
            var slashIndex = key.IndexOf('/');
            if (slashIndex < 0) return -1;
            return key.IndexOf('@', slashIndex);
        }
        return key.IndexOf('@');
    }
}
