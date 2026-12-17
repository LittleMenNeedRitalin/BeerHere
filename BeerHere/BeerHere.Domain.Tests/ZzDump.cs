using BeerHere.Domain.Lingo;
using Xunit;

namespace BeerHere.Domain.Tests;

public sealed class ZzDump
{
    [Fact]
    public void Dump()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var day in new[] { 0, 1, 2, 3 })
        for (var lv = 1; lv <= 8; lv++)
        {
            var d = new DateOnly(2026, 12, 17).AddDays(day);
            var p = LingoGenerator.For(d, lv, LingoKind.Numbers);
            sb.AppendLine($"=== {d} lv{lv} {p.LanguageName}");
            foreach (var e in p.Examples) sb.AppendLine($"  {e.Swedish,4} = {e.Foreign}");
            foreach (var t in p.Tasks) sb.AppendLine($"  TASK {(t.ToForeign ? "->F" : "->S")} {t.Prompt}  =>  {t.Answer}");
            foreach (var r in p.Rules) sb.AppendLine("  RULE " + r);
        }
        File.WriteAllText("C:/Users/abben/AppData/Local/Temp/numdump.txt", sb.ToString());
    }
}
