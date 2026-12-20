using System.Collections.Generic;

namespace Reel360;

internal sealed class VideoItem
{
	public string Title { get; }

	public List<VideoVariant> Variants { get; }

	public int SelectedVariantIndex { get; set; }

	public bool IsStreaming { get; }

	public string Metadata { get; }

	public string Description { get; }

	public string PosterPath { get; }

	/// <summary>
	/// Fileira/categoria do filme na área FILMES (catálogo v2).
	/// Vazia para itens locais e para catálogos v1.
	/// </summary>
	public string Category { get; }

	/// <summary>
	/// URL da capa remota (catálogo v2). Vazia quando só há capa local
	/// em <see cref="PosterPath"/> ou nenhuma capa.
	/// </summary>
	public string PosterUrl { get; }

	public VideoVariant SelectedVariant => Variants[SelectedVariantIndex];

	public bool IsAudio => SelectedVariant.IsAudio;

	public VideoItem(string title, List<VideoVariant> variants, bool isStreaming = false, string metadata = "", string description = "", string posterPath = "", string category = "", string posterUrl = "")
	{
		Title = title;
		Variants = variants;
		IsStreaming = isStreaming;
		Metadata = metadata;
		Description = description;
		PosterPath = posterPath;
		Category = category ?? "";
		PosterUrl = posterUrl ?? "";
	}
}
