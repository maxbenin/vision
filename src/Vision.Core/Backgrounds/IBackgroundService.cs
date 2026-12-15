namespace Vision.Core.Backgrounds;

public interface IBackgroundSource : IDisposable
{
    byte[]? CurrentFrame { get; }
}