using System.Security.Cryptography;
using System.Text;
using BeerHere.Domain.Lingo;
using Xunit;

namespace BeerHere.Domain.Tests;

/// <summary>The days before the new task types are frozen: what people played, answered and got streaks for must never change under them.</summary>
public sealed class LingoFrozenDaysTests
{
    private static string Canon(LingoPuzzle p) => string.Join("\n", new[] { p.Date.ToString("o"), p.Level.ToString(), p.LanguageName, p.Intro, p.Kind.ToString(), p.IsMath.ToString() }
        .Concat(p.Examples.Select(e => e.Foreign + "=" + e.Swedish))
        .Concat(p.Tasks.Select(t => t.Prompt + "|" + t.ToForeign + "|" + t.Answer + "|" + (t.Choices is null ? "" : string.Join(",", t.Choices))))
        .Concat(p.Hints).Concat(p.Rules).Concat(p.Words.Select(w => w.Foreign + ":" + w.Swedish)));

    // "date level kind hash" for 17-22 December 2026, taken from the generator as it was before the new task types
    private const string Golden = """
2026-12-17 1 Sentences 7436EB497557FA90
2026-12-17 1 Numbers 3537531244AB9314
2026-12-17 1 Script 3BB6DBD7C4E0AF74
2026-12-17 2 Sentences 058A1DA322F1AB0F
2026-12-17 2 Numbers 4A965EF64FF298E9
2026-12-17 2 Script 7400EDB201FC8C05
2026-12-17 3 Sentences 12DEFA5ECF6BE14B
2026-12-17 3 Numbers 21F3EB395225DBDA
2026-12-17 3 Script 5F1EBF7E01D06A6D
2026-12-17 4 Sentences 6132E7DCAC87D30D
2026-12-17 4 Numbers 9E1550233565815B
2026-12-17 4 Script F775EDB807CAAFED
2026-12-17 5 Sentences BA1FB0602223B77D
2026-12-17 5 Numbers 04484E42262DAE6F
2026-12-17 5 Script 7446BEDCE003A9D8
2026-12-17 6 Sentences 923B1C19589CAD21
2026-12-17 6 Numbers AE05BFE47F71901D
2026-12-17 6 Script A9E2AFA41C6CF658
2026-12-17 7 Sentences 4BB36F9AAAA92460
2026-12-17 7 Numbers DA195900E26ACE95
2026-12-17 7 Script 9344ED2D43910C48
2026-12-17 8 Sentences 175EACDDA495BF43
2026-12-17 8 Numbers 5F368A9DA1A78001
2026-12-17 8 Script 2F7393776A02BFA8
2026-12-18 1 Sentences BD23B2709EC4707A
2026-12-18 1 Numbers 6CD406312F18BB11
2026-12-18 1 Script D1DE3425E1CE7561
2026-12-18 2 Sentences 844907E449C5E29D
2026-12-18 2 Numbers 85A7818C13E0A32C
2026-12-18 2 Script B0BDE1CF2FDDC86F
2026-12-18 3 Sentences 92558DD89E14EBD5
2026-12-18 3 Numbers 0FAA17163F1695A6
2026-12-18 3 Script 79D7A7A7ACAF63A6
2026-12-18 4 Sentences D06E38BEF2AB9197
2026-12-18 4 Numbers C8762795E1AB1BD1
2026-12-18 4 Script CA90F4FD3975A05B
2026-12-18 5 Sentences D12DDA478615BD67
2026-12-18 5 Numbers 43F966E35C7B72F2
2026-12-18 5 Script 4BD5B6DA18AD480F
2026-12-18 6 Sentences 7F3D7211045BBFB8
2026-12-18 6 Numbers A06ECE13A55D0B83
2026-12-18 6 Script DE63CDFF1658F4EC
2026-12-18 7 Sentences BDCE70BE070EBC3C
2026-12-18 7 Numbers 79AD4DC9D0505816
2026-12-18 7 Script A4FA34E30F6D4C4F
2026-12-18 8 Sentences DFAD11D6EF773F60
2026-12-18 8 Numbers 3291C32AD46C3C4A
2026-12-18 8 Script 8B2B8CFB13453255
2026-12-19 1 Sentences CC38ED461CFD2ACA
2026-12-19 1 Numbers D577BBFCFB300438
2026-12-19 1 Script D1F903F8A6711CCC
2026-12-19 2 Sentences 527DB3DAD73D5BBB
2026-12-19 2 Numbers A94CC49FF4B34B42
2026-12-19 2 Script C848F32D9F981AA0
2026-12-19 3 Sentences 8146A07479ADD3FD
2026-12-19 3 Numbers F2688BF8C3F1E681
2026-12-19 3 Script 4D28B1E5C8659670
2026-12-19 4 Sentences FBD225F932C1AAE4
2026-12-19 4 Numbers 591657EE7FA62B44
2026-12-19 4 Script 8AAB9B200ABD3382
2026-12-19 5 Sentences 95860B5FD014C840
2026-12-19 5 Numbers 1F295F1155BC48D7
2026-12-19 5 Script D422189A7DFFDAAF
2026-12-19 6 Sentences 72DE62D4FE8F1003
2026-12-19 6 Numbers ED413E9C8F5E787E
2026-12-19 6 Script 281329449E450C12
2026-12-19 7 Sentences F792C2DFC1881458
2026-12-19 7 Numbers 6D596D6E141D18FF
2026-12-19 7 Script F89CA707A5FE55F2
2026-12-19 8 Sentences DBF68A659BD0D706
2026-12-19 8 Numbers 699AB38B3ADECA71
2026-12-19 8 Script 9901A0F1DED11E14
2026-12-20 1 Sentences EBB68B1C5141989F
2026-12-20 1 Numbers 190F09D48BED13FD
2026-12-20 1 Script EE2EB0CCF09A52F2
2026-12-20 2 Sentences D87709147F143C53
2026-12-20 2 Numbers A470F9F686EE53DC
2026-12-20 2 Script BA5520AD3D70D991
2026-12-20 3 Sentences 5F3BD893DFF1EA5B
2026-12-20 3 Numbers A2F968D7F18B7B2C
2026-12-20 3 Script D9CBBD361389910E
2026-12-20 4 Sentences 8E8062A89098B4BB
2026-12-20 4 Numbers 9A2D984D8E4DD6D1
2026-12-20 4 Script 54EC71D7AF243C48
2026-12-20 5 Sentences 82F3972430C25853
2026-12-20 5 Numbers 8FA83C94E36BE207
2026-12-20 5 Script C50538A5C447D371
2026-12-20 6 Sentences 5DC62BE63FCC4EE3
2026-12-20 6 Numbers A3084EA9AEDAD664
2026-12-20 6 Script C572CFD8EAC487EE
2026-12-20 7 Sentences B417D1FEB5764FB1
2026-12-20 7 Numbers 12453552E21A3D1C
2026-12-20 7 Script F864E23E1661C595
2026-12-20 8 Sentences 4721E94DF22A1D87
2026-12-20 8 Numbers 8AE4C7C4942C1DC2
2026-12-20 8 Script 1AD01C79FD4CD466
2026-12-21 1 Sentences 3A45B65F46F39716
2026-12-21 1 Numbers 6E0AF7B55426CD54
2026-12-21 1 Script 55F70FEFA6523509
2026-12-21 2 Sentences 72CDEF5BCB3E7727
2026-12-21 2 Numbers 58FE6CBE37943A68
2026-12-21 2 Script 9613CE7785485D5E
2026-12-21 3 Sentences 1D55730F9019A29C
2026-12-21 3 Numbers 9223B29D340A7A91
2026-12-21 3 Script 4813DA62AED12369
2026-12-21 4 Sentences 4051DA8EE200624C
2026-12-21 4 Numbers F52C93AB08EBBBF4
2026-12-21 4 Script 05394DF2BB7B06DE
2026-12-21 5 Sentences 0C559EA74B876098
2026-12-21 5 Numbers 7D3A115ECAD46E36
2026-12-21 5 Script 19C2A96180ED6B27
2026-12-21 6 Sentences F2D3EB1150C376C6
2026-12-21 6 Numbers C5FC1EFCFD71F083
2026-12-21 6 Script 86E5B93C46181E44
2026-12-21 7 Sentences E629B83D9C64E622
2026-12-21 7 Numbers 67E1E18419714A5D
2026-12-21 7 Script 73D4A2A3930CB463
2026-12-21 8 Sentences 119E3EF58B492F86
2026-12-21 8 Numbers 2D4823BF03C5E4EA
2026-12-21 8 Script D7B7B6C79B75F2FF
2026-12-22 1 Sentences 088DF8BC3AF86E19
2026-12-22 1 Numbers BC76A115152CE275
2026-12-22 1 Script 91A885D7C419497D
2026-12-22 2 Sentences C316CC833B252386
2026-12-22 2 Numbers 37A120B7A249E0FB
2026-12-22 2 Script EDF9B2E6DD311B21
2026-12-22 3 Sentences 7857A75D83AC76D1
2026-12-22 3 Numbers 1698C1671B6FCB4B
2026-12-22 3 Script 487F7CE6ED519D3A
2026-12-22 4 Sentences A8815269BDEFEAB9
2026-12-22 4 Numbers 0AFF1DFF05C96C82
2026-12-22 4 Script 22518CF0751B2BFF
2026-12-22 5 Sentences 603E5B55745F317E
2026-12-22 5 Numbers 6B957433CADBF4C6
2026-12-22 5 Script A3AB3CBBF5968497
2026-12-22 6 Sentences 493BF8DA5D6847B0
2026-12-22 6 Numbers A23321D350BBC32D
2026-12-22 6 Script FA7EA6B14B2A9283
2026-12-22 7 Sentences 1EF6C268D7FAD543
2026-12-22 7 Numbers 05BCBDE4B6655710
2026-12-22 7 Script BAF06362B366E6B5
2026-12-22 8 Sentences 2E5CD1AEE77DBC3B
2026-12-22 8 Numbers 419948CD17A2E8F6
2026-12-22 8 Script 5DD286C29AE5AF4C
""";

    [Fact]
    public void Every_day_before_the_new_task_types_is_exactly_the_puzzle_it_was()
    {
        var checkedCount = 0;
        foreach (var line in Golden.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split(' ');
            var puzzle = LingoGenerator.For(DateOnly.Parse(parts[0]), int.Parse(parts[1]), Enum.Parse<LingoKind>(parts[2]));
            Assert.Equal(parts[3], Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Canon(puzzle))))[..16]);
            Assert.True(puzzle.Tasks.All(t => t.Kind == LingoTaskKind.Translate || t.Choices is not null), line);
            checkedCount++;
        }
        Assert.Equal(6 * 8 * 3, checkedCount);
    }

    [Fact]
    public void The_new_task_types_start_on_the_day_given()
    {
        Assert.Equal(5, LingoGenerator.For(LingoGenerator.NewTasksFrom.AddDays(-1), 3).Tasks.Count);
        Assert.Equal(7, LingoGenerator.For(LingoGenerator.NewTasksFrom, 3).Tasks.Count);
    }

    [Fact]
    public void The_first_new_day_only_begins_at_one_in_the_night_so_the_day_before_can_be_finished()
    {
        // Swedish winter time is UTC+1: 00:30 in Sweden on the 23rd is 23:30 UTC on the 22nd
        DateTimeOffset At(int day, int hour, int minute) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));
        Assert.Equal(new DateOnly(2026, 12, 22), LingoGenerator.Today(At(22, 20, 0)));
        Assert.Equal(new DateOnly(2026, 12, 22), LingoGenerator.Today(At(23, 0, 30)));    // after midnight, still the old day
        Assert.Equal(new DateOnly(2026, 12, 23), LingoGenerator.Today(At(23, 1, 0)));
        Assert.Equal(new DateOnly(2026, 12, 23), LingoGenerator.Today(At(23, 14, 0)));
        Assert.Equal(new DateOnly(2026, 12, 24), LingoGenerator.Today(At(24, 0, 10)));    // later days turn at midnight as usual
    }
}
