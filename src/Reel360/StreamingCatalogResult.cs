using System.Collections.Generic;

namespace Reel360;

internal sealed record StreamingCatalogResult(IReadOnlyList<StreamingMovie> Movies, string Message);
