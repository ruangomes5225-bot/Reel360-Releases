namespace Reel360;

internal sealed record UpdateProgress(string Stage, long Current, long Total, string Detail);
