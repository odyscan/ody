using System.Text.Json.Nodes;

namespace Odyssey.OpenCli.Output;

internal static class StringListJsonExtensions
{
    extension(IReadOnlyList<string> values)
    {
        /// <summary>The strings as a JSON array, in order.</summary>
        public JsonArray ToJsonArray()
        {
            var array = new JsonArray();
            foreach (var value in values)
            {
                array.Add(value);
            }
            return array;
        }
    }
}
