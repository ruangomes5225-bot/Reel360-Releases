namespace Reel360;

internal sealed record VideoVariant(string Path, string Label, int QualityRank, int FrameRate, bool IsAudio = false);
