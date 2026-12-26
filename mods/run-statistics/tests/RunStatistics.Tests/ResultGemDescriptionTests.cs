using DewInternal;

namespace RunStatistics.Tests;

internal static class ResultGemDescriptionTests
{
    internal static void Run()
    {
        Predation();
        DivineFaith();
        IndependentBlocks();
        PreserveGuards();
    }

    private static void Predation()
    {
        LocaleNode[] nodes =
        [
            Text("Хищник"), Tag("equipped"), Text("\n(Текущее увеличение: Сила способностей "),
            Expression("boostedAp"), Text(", Урон от атаки "), Expression("boostedAd"),
            Text(", Макс. здоровье "), Expression("boostedHealth"), Text(")"), Tag("/equipped")
        ];
        var original = nodes.ToArray();
        var fields = new Dictionary<string, string>
        {
            ["boostedAp"] = "<b>15</b>", ["boostedAd"] = "8", ["boostedHealth"] = "120"
        };
        var saved = fields.ToArray();
        var visible = ResultGemDescription.RevealProgress(nodes, fields);
        var text = string.Concat(visible.Select(n => n.type == LocaleNodeType.Expression
            ? fields[n.expressionData.raw] : n.textData));
        if (text != "Хищник\n(Текущее увеличение: Сила способностей <b>15</b>, Урон от атаки 8, Макс. здоровье 120)" ||
            !nodes.SequenceEqual(original) || nodes[1].textData != "equipped" || nodes[^1].textData != "/equipped" ||
            !fields.SequenceEqual(saved))
            throw new Exception("Predation must preserve the localized nodes and captured values.");

        fields.Remove("boostedAd");
        Unchanged(nodes, fields);
        foreach (var missing in new[] { null, "  ", "<color=grey>???</color>", "!exp", "!field(key)", "!noinfo(key)" })
        {
            fields["boostedAd"] = missing;
            Unchanged(nodes, fields);
        }
        Unchanged(nodes, new());
    }

    private static void DivineFaith()
    {
        var fields = new Dictionary<string, string> { ["currentStack"] = "13" };
        LocaleNode[] nodes = [Tag("ingame"), Expression("currentStack"), Tag("/ingame")];
        Unchanged(nodes, fields);
        if (!ResultGemDescription.RevealProgress(nodes, fields, true).SequenceEqual([nodes[1]]))
            throw new Exception("Divine Faith progress missing outside a run.");
        LocaleNode[] nested = [Tag("equipped"), Expression("missing"), .. nodes, Tag("/equipped")];
        if (!ReferenceEquals(nested, ResultGemDescription.RevealProgress(nested, fields, true)))
            throw new Exception("A nested block with missing fields must stay hidden.");
        fields.Clear();
        if (!ReferenceEquals(nodes, ResultGemDescription.RevealProgress(nodes, fields, true)))
            throw new Exception("Divine Faith progress shown without captured data.");
    }

    private static void IndependentBlocks()
    {
        var fields = new Dictionary<string, string> { ["progress"] = "0" };
        LocaleNode[] nodes =
        [
            Tag("equipped"), Expression("progress"), Tag("/equipped"),
            Tag("equipped"), Expression("missing"), Tag("/equipped"),
            Tag("equipped"), Text("static"), Tag("/equipped"),
            Tag("ingame"), Tag("equipped"), Expression("progress"), Tag("/equipped"), Tag("/ingame"),
            Tag("equipped"), Tag("ingame"), Expression("progress"), Tag("/ingame"), Tag("/equipped")
        ];
        var visible = ResultGemDescription.RevealProgress(nodes, fields, true);
        if (!visible.SequenceEqual([nodes[1], .. nodes[3..9], nodes[11], nodes[16]]))
            throw new Exception("Only complete equipped blocks may lose their guards, including saved zeroes.");
    }

    private static void PreserveGuards()
    {
        var fields = new Dictionary<string, string> { ["value"] = "12" };
        var open = Tag("equipped");
        var close = Tag("/equipped");
        var value = Expression("value");
        Unchanged([Tag("ingame"), value, Tag("/ingame")], fields);
        Unchanged([open, value], fields);
        Unchanged([close, open, value, close], fields);
        Unchanged([open, open, value, close, close], fields);
        Unchanged([open, Tag("ingame"), value, close, Tag("/ingame")], fields);
        Unchanged([open, value, new LocaleNode { type = LocaleNodeType.Expression }, close], fields);
    }

    private static void Unchanged(LocaleNode[] nodes, Dictionary<string, string> fields)
    {
        if (!ReferenceEquals(nodes, ResultGemDescription.RevealProgress(nodes, fields)))
            throw new Exception("Incomplete or unrelated descriptions must stay untouched.");
    }

    private static LocaleNode Text(string text) => new() { type = LocaleNodeType.Text, textData = text };
    private static LocaleNode Tag(string text) => new() { type = LocaleNodeType.Tag, textData = text };
    private static LocaleNode Expression(string key) =>
        new() { type = LocaleNodeType.Expression, expressionData = new ExpressionData { raw = key } };
}
