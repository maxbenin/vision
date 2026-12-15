using OpenCvSharp;

using Vision.Core.Backgrounds;
using Vision.Core.Effects;
using Vision.Core.Effects.Concealment;
using Vision.Core.Effects.Teleport;
using Vision.Core.Effects.Teleport.Styles;
using Vision.Core.Segmentation;
using Vision.Core.Video;

namespace Vision.Core.Tests;

/// <summary>Os 13 estilos de teletransporte rodando no Linux (OpenCV nativo e, no fim, RVM na CPU).</summary>
public sealed class TeleportStyleTests
{
    private const int W = OutputFormat.Width;
    private const int H = OutputFormat.Height;

    public static TheoryData<string> StyleIds()
    {
        var data = new TheoryData<string>();
        foreach (var style in TeleportStyleCatalog.CreateAll())
        {
            data.Add(style.Id);
            style.Dispose();
        }
        return data;
    }

    [Fact]
    public void Catalog_HasThe13Styles_WithUniqueIdsAndNames()
    {
        var styles = TeleportStyleCatalog.CreateAll();
        try
        {
            Assert.Equal(
                ["blink", "crows", "beam", "substitution", "vortex", "bamf", "flash", "portal", "leaves", "apparition", "lightning", "speed", "rain"],
                styles.Select(s => s.Id));
            Assert.Equal(13, styles.Select(s => s.Name).Distinct().Count());
            Assert.All(styles, s => Assert.InRange(s.DurationSeconds, 0.2, 5));
        }
        finally
        {
            foreach (var s in styles) s.Dispose();
        }
    }

    [Theory]
    [MemberData(nameof(StyleIds))]
    public void Style_RunsAFullVanishAndAppear(string id)
    {
        var styles = TeleportStyleCatalog.CreateAll();
        var style = styles.Single(s => s.Id == id);
        try
        {
            using var person = new Mat();
            using var weights = new Mat();
            using var output = new Mat(H, W, MatType.CV_8UC3, new Scalar(30, 120, 30));

            foreach (bool appearing in new[] { false, true })
            {
                style.Begin(appearing);
                for (int step = 0; step <= 12; step++)
                {
                    float t = step / 12f;
                    var frame = appearing ? TeleportFrame.Appearing(1 - t) : TeleportFrame.Vanishing(t);
                    Person(person, weights);
                    style.Transform(person, weights, frame);
                    Assert.Equal(new Size(W, H), person.Size());
                    Assert.Equal(MatType.CV_8UC3, person.Type());
                    Assert.Equal(new Size(W, H), weights.Size());

                    person.CopyTo(output);
                    style.Overlay(output, frame);
                    Assert.Equal(MatType.CV_8UC3, output.Type());
                }

                if (!appearing)
                    style.Overlay(output, TeleportFrame.Hidden);
            }
        }
        finally
        {
            foreach (var s in styles) s.Dispose();
        }
    }

    [Fact]
    public void BeamColor_CanBeChanged()
    {
        using var beam = new LightBeamTeleportStyle();
        foreach (var color in LightBeamTeleportStyle.Colors)
        {
            beam.Color = color;
            Assert.Same(color, beam.Color);
        }
        Assert.Equal(["red", "blue", "green", "yellow", "pink", "white"], LightBeamTeleportStyle.Colors.Select(c => c.Id));
    }

    /// <summary>
    /// Ciclo completo pelo compositor de verdade (RVM na CPU, fundo de imagem), com o tempo
    /// real do efeito: some, fica escondido mostrando só o fundo e reaparece.
    /// </summary>
    [Theory]
    [InlineData("blink")]
    [InlineData("beam")]
    [InlineData("crows")]
    public void Compositor_TeleportsAndComesBack(string id)
    {
        using var teleport = new TeleportEffect(TeleportStyleCatalog.CreateAll());
        teleport.Style = teleport.Styles.Single(s => s.Id == id);
        using var compositor = new BackgroundCompositor(BackgroundMatter.CreateDefault(useGpu: false), new InpaintConcealment());
        compositor.ReplaceBackground(new SolidBackground(TestImages.Red));

        var frame = new byte[OutputFormat.BufferSize];
        void Render()
        {
            Array.Fill(frame, (byte)128);
            compositor.Apply(frame, teleport);
        }

        Render();
        teleport.Toggle();
        Assert.Equal(TeleportEffect.State.Vanishing, teleport.Current);
        RunUntil(teleport, TeleportEffect.State.Gone, Render);

        Render();
        Assert.True(TestImages.IsRed(frame, 640, 360), "Escondido, o quadro tem que mostrar só o fundo.");

        teleport.Toggle();
        Assert.Equal(TeleportEffect.State.Appearing, teleport.Current);
        RunUntil(teleport, TeleportEffect.State.Visible, Render);
    }

    private static void RunUntil(TeleportEffect teleport, TeleportEffect.State state, Action render)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (teleport.Current != state)
        {
            Assert.True(DateTime.UtcNow < deadline, $"O teletransporte não chegou a {state}.");
            render();
        }
    }

    /// <summary>Uma "pessoa" de teste: um retângulo claro no meio, com a máscara correspondente.</summary>
    private static void Person(Mat person, Mat weights)
    {
        person.Create(new Size(W, H), MatType.CV_8UC3);
        person.SetTo(new Scalar(30, 120, 30));
        weights.Create(new Size(W, H), MatType.CV_32F);
        weights.SetTo(Scalar.All(0));
        var body = new Rect(W / 2 - 160, H / 4, 320, H * 3 / 4);
        person[body].SetTo(new Scalar(150, 170, 210));
        weights[body].SetTo(Scalar.All(1));
    }

    private sealed class SolidBackground : IBackgroundSource
    {
        public SolidBackground(Scalar color)
        {
            using var mat = new Mat(H, W, MatType.CV_8UC3, color);
            CurrentFrame = new byte[OutputFormat.BufferSize];
            System.Runtime.InteropServices.Marshal.Copy(mat.Data, CurrentFrame, 0, CurrentFrame.Length);
        }

        public byte[]? CurrentFrame { get; }

        public void Dispose() { }
    }
}
