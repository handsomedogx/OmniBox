using System.Text;
using DiffPlex;

partial class Box
{
    record SpanChange(int Start, int End, int Count);
    record Change(SpanChange Old, SpanChange New)
    {
        public string Kind => Old.Count == 0 ? "新增" : New.Count == 0 ? "删除" : "修改";
    }
    record Unit(string Key, int Start, int End);
    sealed class TokenLists(string[] left, string[] right) : IChunker
    {
        public IReadOnlyList<string> Chunk(string side) => side == "left" ? left : right;
    }
    static List<Unit> Units(string text, bool spaces, bool foldCase, CancellationToken ct)
    {
        var result = new List<Unit>();
        var cursor = StringInfo.GetTextElementEnumerator(text);
        while (cursor.MoveNext())
        {
            ct.ThrowIfCancellationRequested();
            var value = cursor.GetTextElement();
            if (spaces && string.IsNullOrWhiteSpace(value)) continue;
            var key = value is "\r" or "\r\n" ? "\n" : foldCase ? value.ToUpperInvariant() : value;
            result.Add(new(key, cursor.ElementIndex, cursor.ElementIndex + value.Length));
        }
        return result;
    }
    static List<Change> Compare(string a, string b, bool spaces = false, bool foldCase = false, CancellationToken ct = default)
    {
        var result = new List<Change>();
        if (a == b) return result;
        var x = Units(a, spaces, foldCase, ct);
        var y = Units(b, spaces, foldCase, ct);
        static SpanChange RangeOf(List<Unit> units, int start, int end, int length)
        {
            var pos = start < units.Count ? units[start].Start : length;
            return new(pos, start == end ? pos : units[end - 1].End, end - start);
        }
        static int[] Lines(List<Unit> tokens, int first, int last)
        {
            List<int> indices = [first];
            for (int i = first; i < last; i++) if (tokens[i].Key == "\n") indices.Add(i + 1);
            if (indices[^1] != last) indices.Add(last);
            return indices.ToArray();
        }
        static string[] Keys(List<Unit> tokens, int[] edges)
        {
            var keys = new string[edges.Length - 1];
            for (int i = 0; i < keys.Length; i++)
            {
                var s = new StringBuilder();
                for (int j = edges[i]; j < edges[i + 1]; j++) s.Append(tokens[j].Key);
                keys[i] = s.ToString();
            }
            return keys;
        }
        void Refine(int i, int endX, int j, int endY, bool byLine)
        {
            ct.ThrowIfCancellationRequested();
            // Prefer a complete shared ending when an opening word is repeated.
            while (endX > i && endY > j && x[endX - 1].Key == y[endY - 1].Key) { endX--; endY--; }
            while (i < endX && j < endY && x[i].Key == y[j].Key) { i++; j++; }
            if (i == endX && j == endY) return;
            void Emit(int l, int r, int u, int v) => result.Add(new(RangeOf(x, l, r, a.Length), RangeOf(y, u, v, b.Length)));
            if (i == endX || j == endY) { Emit(i, endX, j, endY); return; }
            if (byLine && endX - i + endY - j > 4000)
            {
                var left = Lines(x, i, endX); var right = Lines(y, j, endY);
                if (left.Length + right.Length <= 8000)
                {
                    var lines = new TokenLists(Keys(x, left), Keys(y, right));
                    foreach (var d in Differ.Instance.CreateDiffs("left", "right", false, false, lines).DiffBlocks)
                        Refine(left[d.DeleteStartA], left[d.DeleteStartA + d.DeleteCountA], right[d.InsertStartB], right[d.InsertStartB + d.InsertCountB], false);
                    return;
                }
            }
            if (endX - i + endY - j > 12000) { Emit(i, endX, j, endY); return; }
            var chars = new TokenLists(x.GetRange(i, endX - i).Select(t => t.Key).ToArray(), y.GetRange(j, endY - j).Select(t => t.Key).ToArray());
            foreach (var d in Differ.Instance.CreateDiffs("left", "right", false, false, chars).DiffBlocks)
                Emit(i + d.DeleteStartA, i + d.DeleteStartA + d.DeleteCountA, j + d.InsertStartB, j + d.InsertStartB + d.InsertCountB);
        }
        Refine(0, x.Count, 0, y.Count, true);
        return result;
    }
    static string Report(string a, string b, List<Change> changes)
    {
        if (changes.Count == 0) return "没有差异";
        var s = new StringBuilder();
        foreach (var c in changes)
        {
            if (c.Old.Count > 0) s.Append("− ").AppendLine(a[c.Old.Start..c.Old.End]);
            if (c.New.Count > 0) s.Append("+ ").AppendLine(b[c.New.Start..c.New.End]);
        }
        // Remove only the separator we appended, preserving any changed line breaks.
        return s.ToString(0, s.Length - Environment.NewLine.Length);
    }
}
