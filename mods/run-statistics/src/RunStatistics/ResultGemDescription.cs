using System.Collections.Generic;
using DewInternal;

namespace RunStatistics
{
    internal static class ResultGemDescription
    {
        internal static IReadOnlyList<LocaleNode> RevealProgress(IReadOnlyList<LocaleNode> nodes,
            IReadOnlyDictionary<string, string> fields, bool revealInGame = false)
        {
            // Validate each outer block as a whole, including any nested guards.
            List<LocaleNode> result = null;
            var guards = new Stack<string>();
            var start = 0;
            var copied = 0;
            for (var i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                if (node?.type != LocaleNodeType.Tag)
                    continue;

                var tag = node.textData;
                if (tag is "equipped" or "ingame")
                {
                    if (guards.Contains(tag))
                        return nodes;
                    if (guards.Count == 0)
                        start = i;
                    guards.Push(tag);
                    continue;
                }

                if (guards.Count == 0 || tag != "/" + guards.Pop())
                    return nodes;
                if (guards.Count > 0 || !HasProgress(nodes, start, i, fields, revealInGame))
                    continue;

                result ??= new List<LocaleNode>(nodes.Count);
                for (; copied < start; copied++)
                    result.Add(nodes[copied]);
                for (; copied <= i; copied++)
                    if (nodes[copied].type != LocaleNodeType.Tag)
                        result.Add(nodes[copied]);
            }

            if (result == null || guards.Count != 0)
                return nodes;
            for (; copied < nodes.Count; copied++)
                result.Add(nodes[copied]);
            return result;
        }

        private static bool HasProgress(IReadOnlyList<LocaleNode> nodes, int start, int end,
            IReadOnlyDictionary<string, string> fields, bool revealInGame)
        {
            var found = false;
            for (var i = start; i < end; i++)
            {
                var node = nodes[i];
                if (!revealInGame && node?.type == LocaleNodeType.Tag && node.textData == "ingame")
                    return false;
                if (node?.type is LocaleNodeType.Text or LocaleNodeType.Tag)
                    continue;
                var key = node?.expressionData?.raw;
                if (node?.type != LocaleNodeType.Expression || string.IsNullOrWhiteSpace(key) ||
                    !fields.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value) ||
                    value.Contains("???") || value.Contains("!exp") || value.Contains("!field") || value.Contains("!noinfo"))
                    return false;
                found = true;
            }
            return found;
        }
    }
}
