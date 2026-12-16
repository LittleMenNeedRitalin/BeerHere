using Lykke.Web;

namespace Lykke.Web.Tests;

public class ImageStoreTests
{
    [Fact]
    public void Real_pictures_are_recognised_by_their_first_bytes()
    {
        Assert.Equal("jpg", ImageStore.Detect([0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Equal("png", ImageStore.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]));
        Assert.Equal("gif", ImageStore.Detect("GIF89a......"u8));
        Assert.Equal("webp", ImageStore.Detect("RIFF\0\0\0\0WEBP"u8));
    }

    [Fact]
    public void Scripts_svg_and_text_are_not_pictures()
    {
        Assert.Null(ImageStore.Detect("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8));
        Assert.Null(ImageStore.Detect("<html><script>"u8));
        Assert.Null(ImageStore.Detect([]));
    }

    [Theory]
    [InlineData("0123456789abcdef.jpg", true)]
    [InlineData("0123456789abcdef.webp", true)]
    [InlineData("../secret.jpg", false)]
    [InlineData("0123456789abcdef.svg", false)]
    [InlineData("0123456789ABCDEF.jpg", false)]
    [InlineData("0123456789abcdef.jpg/../x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_names_we_made_ourselves_are_used(string? name, bool valid) => Assert.Equal(valid, ImageStore.ValidName(name));

    [Fact]
    public void Events_keep_clean_extra_info_and_only_valid_pictures()
    {
        var e = new LykkeEvent("", "2030-05-01", "20:00", "concert", "Band", "", "", "Fri entré", "18 år", new string('x', 4000),
            ["0123456789abcdef.jpg", "../../etc/passwd", "0123456789abcdef.jpg", "aaaaaaaaaaaaaaaa.png", "bbbbbbbbbbbbbbbb.png", "cccccccccccccccc.png", "dddddddddddddddd.png"]);
        var clean = LykkeStore.Clean(new LykkeLive(LykkeStore.Empty.Banner, [e])).Events.Single();
        Assert.Equal("Fri entré", clean.Price);
        Assert.Equal("18 år", clean.Age);
        Assert.Equal(3000, clean.More.Length);
        Assert.Equal(ImageStore.MaxPerEvent, clean.Images!.Count);
        Assert.DoesNotContain("../../etc/passwd", clean.Images);
        Assert.Equal(clean.Images.Distinct().Count(), clean.Images.Count);
    }

    [Fact]
    public void Old_saved_files_without_the_new_fields_still_load()
    {
        var json = "{\"banner\":{\"on\":false,\"text\":\"\",\"link\":\"\"},\"events\":[{\"id\":\"ab12\",\"date\":\"2030-05-01\",\"time\":\"\",\"kind\":\"event\",\"title\":\"Gammal\",\"text\":\"\",\"link\":\"\"}]}";
        var data = System.Text.Json.JsonSerializer.Deserialize<LykkeLive>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        var clean = LykkeStore.Clean(data);
        Assert.Equal("Gammal", clean.Events.Single().Title);
        Assert.Empty(clean.Events.Single().Images ?? []);
    }
}
