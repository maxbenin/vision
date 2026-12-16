using Vision.Cli;
using Vision.Core.Backgrounds;
using Vision.Core.Effects.Teleport;

namespace Vision.Linux.Tests;

public sealed class EffectSelectorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("vision-fx-").FullName;
    private readonly List<BackgroundItem> _library;

    public EffectSelectorTests()
    {
        _library =
        [
            BackgroundItem.None,
            new BackgroundItem { Name = "black", FilePath = "/opt/vision/Assets/Backgrounds/black.png" },
            new BackgroundItem { Name = "Praia ao pôr do sol", FilePath = "/home/max/.config/Vision/Backgrounds/praia.jpg" },
            new BackgroundItem { Name = "Escritório", FilePath = "/home/max/.config/Vision/Backgrounds/escritorio.mp4", IsVideo = true },
        ];
    }

    [Theory]
    [InlineData("none")]
    [InlineData("NENHUM")]
    [InlineData("0")]
    public void Background_None(string arg) =>
        Assert.True(EffectSelector.ResolveBackground(arg, _library, _ => false).IsNone);

    [Theory]
    [InlineData("1", "black")]
    [InlineData("BLACK", "black")]
    [InlineData("praia", "Praia ao pôr do sol")]
    [InlineData("escrit", "Escritório")]
    public void Background_ByNumberOrName(string arg, string expected) =>
        Assert.Equal(expected, EffectSelector.ResolveBackground(arg, _library, _ => false).Name);

    [Fact]
    public void Background_AnyFileOutsideTheLibrary()
    {
        var path = Path.Combine(_dir, "minha sala.webm");
        File.WriteAllText(path, "");

        var item = EffectSelector.ResolveBackground(path, _library);

        Assert.Equal("minha sala", item.Name);
        Assert.True(item.IsVideo);
        Assert.Equal(path, item.FilePath);
    }

    [Theory]
    [InlineData("9")]
    [InlineData("montanha")]
    [InlineData("o")] // serve para vários
    [InlineData("/nao/existe.png")]
    public void Background_Errors(string arg) =>
        Assert.Throws<ArgumentException>(() => EffectSelector.ResolveBackground(arg, _library, _ => false));

    [Fact]
    public void Background_UnsupportedFile()
    {
        var path = Path.Combine(_dir, "notas.txt");
        File.WriteAllText(path, "");
        Assert.Throws<ArgumentException>(() => EffectSelector.ResolveBackground(path, _library));
    }

    [Fact]
    public void SavedBackground_FromLibraryOrStillExistingFile()
    {
        Assert.Equal("black", EffectSelector.FindSaved("/opt/vision/Assets/Backgrounds/black.png", _library, _ => false)!.Name);
        Assert.Null(EffectSelector.FindSaved("/apagado.png", _library, _ => false));
        Assert.Null(EffectSelector.FindSaved(null, _library));

        var path = Path.Combine(_dir, "fora.png");
        File.WriteAllText(path, "");
        Assert.Equal("fora", EffectSelector.FindSaved(path, _library)!.Name);
    }

    [Fact]
    public void NextBackground_CyclesThroughNone()
    {
        var current = BackgroundItem.None;
        var seen = new List<string>();
        for (int i = 0; i < 5; i++)
        {
            current = EffectSelector.NextBackground(_library, current);
            seen.Add(current.Name);
        }
        Assert.Equal(["black", "Praia ao pôr do sol", "Escritório", BackgroundItem.None.Name, "black"], seen);

        // Um arquivo de fora da biblioteca volta para o começo.
        var outside = new BackgroundItem { Name = "x", FilePath = "/tmp/x.png" };
        Assert.True(EffectSelector.NextBackground(_library, outside).IsNone);
    }

    [Fact]
    public void Styles_ByIdNumberOrName_AndCycle()
    {
        var styles = TeleportStyleCatalog.CreateAll();
        try
        {
            Assert.Equal("beam", EffectSelector.ResolveStyle("BEAM", styles).Id);
            Assert.Equal("blink", EffectSelector.ResolveStyle("1", styles).Id);
            Assert.Equal("rain", EffectSelector.ResolveStyle("13", styles).Id);
            Assert.Equal("bamf", EffectSelector.ResolveStyle(styles[5].Name, styles).Id);
            Assert.Throws<ArgumentException>(() => EffectSelector.ResolveStyle("0", styles));
            Assert.Throws<ArgumentException>(() => EffectSelector.ResolveStyle("teleporte", styles));

            Assert.Same(styles[1], EffectSelector.NextStyle(styles, styles[0]));
            Assert.Same(styles[0], EffectSelector.NextStyle(styles, styles[^1]));
        }
        finally
        {
            foreach (var s in styles) s.Dispose();
        }
    }

    [Fact]
    public void Colors()
    {
        Assert.Equal("pink", EffectSelector.ResolveColor("Pink").Id);
        Assert.Throws<ArgumentException>(() => EffectSelector.ResolveColor("roxo"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
