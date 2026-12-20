namespace Reel360;

/// <summary>
/// Um filme do catálogo de streaming.
/// <para>
/// <see cref="Category"/> e <see cref="PosterUrl"/> foram adicionados no
/// formato de catálogo v2 (0.4.0) e são opcionais: catálogos v1 continuam
/// válidos, com categoria vazia (a UI usa "Catálogo") e sem capa remota.
/// </para>
/// </summary>
internal sealed record StreamingMovie(
	string Id,
	string Title,
	int? Year,
	string Description,
	string Rights,
	string SourceUrl,
	string StreamUrl,
	string PosterPath,
	string Category = "",
	string PosterUrl = "");
