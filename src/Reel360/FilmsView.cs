using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Adk360.Controls;
using Adk360.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Reel360;

/// <summary>
/// Área FILMES (0.4.0): navegador de filmes com destaque (hero) no topo e
/// fileiras horizontais por categoria, navegação 2D por controle, painel de
/// detalhes antes de assistir e busca por título.
///
/// É o padrão de interação popularizado pelos serviços de streaming, com a
/// identidade visual própria do Reel360 (paleta, logo e textos do app; sem
/// marca ou trade dress de terceiros).
///
/// Escalabilidade: só uma janela é renderizada por vez (2 fileiras × 6 cards),
/// então centenas de filmes no catálogo não criam centenas de controles.
/// As capas usam o cache LRU com thumbnail de MainView.GetPosterBitmap /
/// GetRemotePosterBitmap.
/// </summary>
public sealed partial class MainView
{
	private const int FilmVisibleRows = 2;

	private const int FilmVisibleCards = 6;

	private const int FilmSearchVisibleResults = 8;

	// Ordem preferencial das fileiras; categorias fora da lista entram depois,
	// na ordem em que aparecem no catálogo. Sem categoria (catálogo v1) cai
	// em "Catálogo".
	private static readonly string[] FilmCategoryOrder =
	{
		"Destaques",
		"Animação e open movies",
		"Terror e cult",
		"Clássicos",
		"Comédia",
		"Catálogo"
	};

	private sealed class FilmRow
	{
		public string Category = "";

		public List<VideoItem> Items = new List<VideoItem>();

		// Coluna lembrada ao sair e voltar para a fileira.
		public int Column;
	}

	private readonly List<FilmRow> filmRows = new List<FilmRow>();

	private int filmRowIndex;

	private readonly Grid filmOverlay;

	private readonly Grid filmDetailsOverlay;

	private readonly Grid filmSearchOverlay;

	private readonly Image filmHeroArtwork = new Image
	{
		Stretch = Stretch.UniformToFill,
		Opacity = 0.78
	};

	private readonly TextBlock filmHeroEyebrow = Text("REEL360  ·  CINEMA GRATUITO", 11.0, Accent, FontWeight.Bold);

	private readonly TextBlock filmHeroTitle = Text("", 40.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock filmHeroMeta = Text("", 14.0, Aqua, FontWeight.Bold);

	private readonly TextBlock filmHeroDescription = Text("", 15.0, Color.FromRgb(222, 228, 239));

	private readonly TextBlock filmStatusLine = Text("", 12.0, Color.FromRgb(183, 191, 204), FontWeight.Bold);

	private readonly StackPanel filmRowsPanel = new StackPanel
	{
		Spacing = 10.0
	};

	private readonly Image filmDetailsArtwork = new Image
	{
		Stretch = Stretch.UniformToFill
	};

	private readonly TextBlock filmDetailsTitle = Text("", 30.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock filmDetailsMeta = Text("", 14.0, Aqua, FontWeight.Bold);

	private readonly TextBlock filmDetailsDescription = Text("", 15.0, Color.FromRgb(222, 228, 239));

	private readonly TextBlock filmDetailsSource = Text("", 12.0, Color.FromRgb(166, 176, 194));

	private readonly OnScreenKeyboard filmKeyboard = new OnScreenKeyboard
	{
		Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789",
		SpaceText = "espaço",
		DeleteText = "apagar",
		ClearText = "limpar",
		SystemKeyboard = true,
		SystemKeyboardTitle = "Buscar filme",
		SystemKeyboardDescription = "Digite parte do título",
		MaxLength = 40
	};

	private readonly TextBlock filmSearchQuery = Text("", 24.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock filmSearchCount = Text("", 13.0, Aqua, FontWeight.Bold);

	private readonly StackPanel filmSearchResultsPanel = new StackPanel
	{
		Spacing = 6.0
	};

	private readonly List<VideoItem> filmSearchResults = new List<VideoItem>();

	private int filmSearchIndex;

	private VideoItem FocusedFilm
	{
		get
		{
			if (filmRows.Count == 0)
			{
				return null;
			}
			FilmRow row = filmRows[Math.Clamp(filmRowIndex, 0, filmRows.Count - 1)];
			if (row.Items.Count == 0)
			{
				return null;
			}
			return row.Items[Math.Clamp(row.Column, 0, row.Items.Count - 1)];
		}
	}

	// ------------------------------------------------------------------ build

	private Grid BuildFilmOverlay()
	{
		Grid root = new Grid
		{
			Margin = new Thickness(52.0, 20.0, 52.0, 16.0),
			RowDefinitions = new RowDefinitions("50,218,*,28"),
			IsVisible = false
		};

		// Cabeçalho: marca do Reel360 + área + versão.
		Grid header = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
			VerticalAlignment = VerticalAlignment.Center
		};
		StackPanel brand = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		brand.Children.Add(Text("REEL", 28.0, Colors.White, FontWeight.Bold));
		brand.Children.Add(Text("360", 28.0, Accent, FontWeight.Bold));
		brand.Children.Add(new Border
		{
			Width = 1.0,
			Height = 26.0,
			Background = new SolidColorBrush(Color.FromArgb(100, 225, 232, 245)),
			Margin = new Thickness(8.0, 0.0)
		});
		brand.Children.Add(Text("FILMES\nSTREAMING GRATUITO", 10.0, Color.FromRgb(176, 190, 211), FontWeight.Bold));
		header.Children.Add(brand);
		StackPanel headerRight = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 12.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		headerRight.Children.Add(Chip("X  BUSCAR", Aqua));
		headerRight.Children.Add(Chip("VERSÃO " + UpdateService.CurrentVersion, Color.FromRgb(221, 228, 241)));
		header.Children.Add(headerRight);
		Grid.SetColumn(headerRight, 2);
		root.Children.Add(header);
		Grid.SetRow(header, 0);

		// Destaque (hero) do filme focado.
		Border heroFrame = new Border
		{
			CornerRadius = new CornerRadius(20.0),
			BorderBrush = new SolidColorBrush(Color.FromArgb(110, Accent.R, Accent.G, Accent.B)),
			BorderThickness = new Thickness(1.0),
			Background = new SolidColorBrush(Color.FromRgb(14, 18, 34)),
			ClipToBounds = true,
			Margin = new Thickness(0.0, 4.0, 0.0, 12.0)
		};
		Grid hero = new Grid();
		hero.Children.Add(new Border
		{
			Background = new LinearGradientBrush
			{
				StartPoint = new RelativePoint(0.0, 0.0, RelativeUnit.Relative),
				EndPoint = new RelativePoint(1.0, 1.0, RelativeUnit.Relative),
				GradientStops = new GradientStops
				{
					new GradientStop(Color.FromRgb(28, 30, 67), 0.0),
					new GradientStop(Color.FromRgb(83, 27, 68), 0.55),
					new GradientStop(Color.FromRgb(23, 79, 101), 1.0)
				}
			}
		});
		hero.Children.Add(filmHeroArtwork);
		hero.Children.Add(new Border
		{
			Background = new LinearGradientBrush
			{
				StartPoint = new RelativePoint(0.0, 0.5, RelativeUnit.Relative),
				EndPoint = new RelativePoint(1.0, 0.5, RelativeUnit.Relative),
				GradientStops = new GradientStops
				{
					new GradientStop(Color.FromArgb(225, 6, 9, 18), 0.0),
					new GradientStop(Color.FromArgb(150, 8, 11, 21), 0.55),
					new GradientStop(Color.FromArgb(25, 8, 11, 21), 1.0)
				}
			}
		});
		StackPanel heroText = new StackPanel
		{
			Spacing = 6.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(26.0, 14.0),
			MaxWidth = 720.0,
			HorizontalAlignment = HorizontalAlignment.Left
		};
		filmHeroDescription.MaxLines = 3;
		filmHeroDescription.TextTrimming = TextTrimming.CharacterEllipsis;
		heroText.Children.Add(filmHeroEyebrow);
		heroText.Children.Add(filmHeroTitle);
		heroText.Children.Add(filmHeroMeta);
		heroText.Children.Add(filmHeroDescription);
		StackPanel heroButtons = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		heroButtons.Children.Add(FilmButton("▶  ASSISTIR", "START", Accent, filled: true));
		heroButtons.Children.Add(FilmButton("DETALHES", "A", Aqua, filled: false));
		heroText.Children.Add(heroButtons);
		hero.Children.Add(heroText);
		heroFrame.Child = hero;
		root.Children.Add(heroFrame);
		Grid.SetRow(heroFrame, 1);

		// Fileiras por categoria (janela virtualizada).
		root.Children.Add(filmRowsPanel);
		Grid.SetRow(filmRowsPanel, 2);

		Grid footer = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto"),
			VerticalAlignment = VerticalAlignment.Center
		};
		footer.Children.Add(filmStatusLine);
		TextBlock controls = Text("← →  NAVEGAR   ·   ↑ ↓  FILEIRA   ·   LB/RB  PÁGINA   ·   A  DETALHES   ·   X  BUSCAR   ·   Y  ÁREA   ·   B  VOLTAR",
			12.0, Color.FromRgb(168, 177, 193), FontWeight.Bold);
		footer.Children.Add(controls);
		Grid.SetColumn(controls, 1);
		root.Children.Add(footer);
		Grid.SetRow(footer, 3);

		return root;
	}

	private static Border FilmButton(string label, string button, Color accent, bool filled)
	{
		StackPanel content = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		content.Children.Add(new Border
		{
			MinWidth = 30.0,
			Height = 30.0,
			Padding = new Thickness(6.0, 0.0),
			Background = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)),
			CornerRadius = new CornerRadius(9.0),
			Child = CenteredText(button, button.Length > 1 ? 11 : 16, Colors.White, FontWeight.Bold)
		});
		content.Children.Add(Text(label, 15.0, Colors.White, FontWeight.Bold));
		return new Border
		{
			Background = filled
				? (IBrush)AccentGradient(accent)
				: new SolidColorBrush(Color.FromArgb(42, accent.R, accent.G, accent.B)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(150, accent.R, accent.G, accent.B)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(13.0),
			Padding = new Thickness(16.0, 10.0),
			Child = content
		};
	}

	private Grid BuildFilmDetailsOverlay()
	{
		Grid root = new Grid
		{
			Background = new SolidColorBrush(Color.FromArgb(190, 4, 6, 12)),
			IsVisible = false
		};
		Border panel = new Border
		{
			Width = 860.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Background = new SolidColorBrush(Color.FromRgb(13, 17, 31)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(140, Accent.R, Accent.G, Accent.B)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(22.0),
			Padding = new Thickness(26.0),
			BoxShadow = new BoxShadows(new BoxShadow
			{
				Color = Color.FromArgb(120, 0, 0, 0),
				Blur = 34.0,
				OffsetY = 10.0
			})
		};
		Grid layout = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("300,*"),
			ColumnSpacing = 24.0
		};
		Border artworkFrame = new Border
		{
			Height = 300.0,
			CornerRadius = new CornerRadius(16.0),
			Background = new SolidColorBrush(Color.FromArgb(54, Accent.R, Accent.G, Accent.B)),
			ClipToBounds = true,
			Child = filmDetailsArtwork
		};
		layout.Children.Add(artworkFrame);
		StackPanel text = new StackPanel
		{
			Spacing = 10.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		filmDetailsDescription.MaxLines = 7;
		filmDetailsDescription.TextTrimming = TextTrimming.CharacterEllipsis;
		filmDetailsSource.TextWrapping = TextWrapping.Wrap;
		text.Children.Add(Text("REEL360  ·  DETALHES DO FILME", 11.0, Accent, FontWeight.Bold));
		text.Children.Add(filmDetailsTitle);
		text.Children.Add(filmDetailsMeta);
		text.Children.Add(filmDetailsDescription);
		text.Children.Add(filmDetailsSource);
		StackPanel buttons = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		buttons.Children.Add(FilmButton("▶  ASSISTIR AGORA", "A", Accent, filled: true));
		buttons.Children.Add(FilmButton("VOLTAR", "B", Aqua, filled: false));
		text.Children.Add(buttons);
		text.Children.Add(Text("A reprodução usa internet e não salva o arquivo completo no Xbox.",
			12.0, Color.FromRgb(166, 176, 194)));
		layout.Children.Add(text);
		Grid.SetColumn(text, 1);
		panel.Child = layout;
		root.Children.Add(panel);
		return root;
	}

	private Grid BuildFilmSearchOverlay()
	{
		Grid root = new Grid
		{
			Background = new SolidColorBrush(Color.FromArgb(205, 4, 6, 12)),
			IsVisible = false
		};
		Border panel = new Border
		{
			Width = 1060.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Background = new SolidColorBrush(Color.FromRgb(13, 17, 31)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(140, Aqua.R, Aqua.G, Aqua.B)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(22.0),
			Padding = new Thickness(26.0)
		};
		StackPanel content = new StackPanel
		{
			Spacing = 12.0
		};
		content.Children.Add(Text("REEL360  ·  BUSCAR FILME", 11.0, Aqua, FontWeight.Bold));
		Grid queryRow = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto")
		};
		filmSearchQuery.Text = "Digite para buscar…";
		queryRow.Children.Add(filmSearchQuery);
		queryRow.Children.Add(filmSearchCount);
		Grid.SetColumn(filmSearchCount, 1);
		content.Children.Add(queryRow);
		Grid columns = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*"),
			ColumnSpacing = 26.0
		};
		// Teclado compacto para caber no painel em 720p.
		filmKeyboard.TileWidth = 46.0;
		filmKeyboard.TileHeight = 42.0;
		filmKeyboard.Spacing = 5.0;
		filmKeyboard.Lines = 8;
		columns.Children.Add(filmKeyboard);
		columns.Children.Add(filmSearchResultsPanel);
		Grid.SetColumn(filmSearchResultsPanel, 1);
		content.Children.Add(columns);
		content.Children.Add(Text("A  DIGITAR   ·   X  APAGAR   ·   Y  TECLADO DO XBOX   ·   LB/RB  ESCOLHER RESULTADO   ·   START  IR PARA O FILME   ·   B  FECHAR",
			12.0, Color.FromRgb(168, 177, 193), FontWeight.Bold));
		panel.Child = content;
		root.Children.Add(panel);

		filmKeyboard.TextChanged += (sender, args) => UpdateFilmSearchResults();
		return root;
	}

	// ------------------------------------------------------------- agrupamento

	private void RebuildFilmRows()
	{
		VideoItem previouslyFocused = FocusedFilm;
		filmRows.Clear();

		Dictionary<string, FilmRow> byCategory = new Dictionary<string, FilmRow>(StringComparer.OrdinalIgnoreCase);
		List<FilmRow> inCatalogOrder = new List<FilmRow>();
		foreach (VideoItem movie in streamingVideos)
		{
			string category = string.IsNullOrWhiteSpace(movie.Category) ? "Catálogo" : movie.Category.Trim();
			if (!byCategory.TryGetValue(category, out FilmRow row))
			{
				row = new FilmRow { Category = category };
				byCategory[category] = row;
				inCatalogOrder.Add(row);
			}
			row.Items.Add(movie);
		}

		foreach (string preferred in FilmCategoryOrder)
		{
			if (byCategory.TryGetValue(preferred, out FilmRow row))
			{
				filmRows.Add(row);
				inCatalogOrder.Remove(row);
			}
		}
		filmRows.AddRange(inCatalogOrder);

		filmRowIndex = 0;
		if (previouslyFocused != null)
		{
			for (int r = 0; r < filmRows.Count; r++)
			{
				int column = filmRows[r].Items.IndexOf(previouslyFocused);
				if (column >= 0)
				{
					filmRowIndex = r;
					filmRows[r].Column = column;
					break;
				}
			}
		}
	}

	// ------------------------------------------------------------------ render

	private void UpdateFilmBrowser()
	{
		UpdateFilmHero();
		RenderFilmRows();
	}

	private void UpdateFilmHero()
	{
		VideoItem movie = FocusedFilm;
		if (movie == null)
		{
			filmHeroArtwork.Source = null;
			filmHeroEyebrow.Text = "REEL360  ·  CINEMA GRATUITO";
			filmHeroTitle.Text = streamingCatalogBusy ? "Preparando o cinema" : "Filmes em streaming";
			filmHeroMeta.Text = streamingCatalogBusy ? "CARREGANDO CATÁLOGO" : "0 FILMES ONLINE";
			filmHeroDescription.Text = streamingCatalogBusy
				? "Carregando o catálogo. O filme será recebido em trechos, sem guardar o arquivo completo no Xbox."
				: streamingStatus + " O filme completo não é salvo no Xbox; assistir ainda consome dados da internet.";
			filmStatusLine.Text = streamingStatus.ToUpperInvariant();
			return;
		}

		FilmRow row = filmRows[filmRowIndex];
		filmHeroArtwork.Source = GetFilmPosterBitmap(movie);
		filmHeroEyebrow.Text = "REEL360  ·  " + row.Category.ToUpperInvariant();
		filmHeroTitle.Text = movie.Title;
		filmHeroMeta.Text = movie.Metadata;
		string description = movie.Description.Split('\n')[0];
		filmHeroDescription.Text = description;
		filmStatusLine.Text = $"{streamingVideos.Count} FILMES  ·  {row.Category.ToUpperInvariant()} {row.Column + 1}/{row.Items.Count}  ·  {streamingStatus}".ToUpperInvariant();
	}

	private void RenderFilmRows()
	{
		filmRowsPanel.Children.Clear();
		if (filmRows.Count == 0)
		{
			string title = streamingCatalogBusy ? "Preparando o catálogo" : "Catálogo indisponível";
			string message = streamingCatalogBusy ? "Carregando filmes gratuitos e capas." : streamingStatus;
			Border empty = BuildEmptyStateCard("▶", title, message, Accent);
			empty.Height = 112.0;
			filmRowsPanel.Children.Add(empty);
			return;
		}

		int startRow = Math.Clamp(filmRowIndex - (FilmVisibleRows - 1), 0, Math.Max(0, filmRows.Count - FilmVisibleRows));
		if (filmRowIndex < startRow)
		{
			startRow = filmRowIndex;
		}
		int endRow = Math.Min(filmRows.Count, startRow + FilmVisibleRows);

		for (int r = startRow; r < endRow; r++)
		{
			FilmRow row = filmRows[r];
			bool rowFocused = r == filmRowIndex;

			Grid titleRow = new Grid
			{
				ColumnDefinitions = new ColumnDefinitions("*,Auto")
			};
			TextBlock rowTitle = Text(row.Category, 17.0,
				rowFocused ? Colors.White : Color.FromRgb(176, 187, 205), FontWeight.Bold);
			titleRow.Children.Add(rowTitle);
			TextBlock rowCount = Text($"{row.Column + 1} / {row.Items.Count}", 12.0,
				rowFocused ? Aqua : Color.FromRgb(130, 142, 163), FontWeight.Bold);
			titleRow.Children.Add(rowCount);
			Grid.SetColumn(rowCount, 1);
			filmRowsPanel.Children.Add(titleRow);

			StackPanel cards = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Spacing = 10.0
			};
			int startColumn = Math.Clamp(row.Column - 2, 0, Math.Max(0, row.Items.Count - FilmVisibleCards));
			if (row.Column < startColumn)
			{
				startColumn = row.Column;
			}
			int endColumn = Math.Min(row.Items.Count, startColumn + FilmVisibleCards);
			for (int c = startColumn; c < endColumn; c++)
			{
				cards.Children.Add(BuildFilmCard(row.Items[c], rowFocused && c == row.Column));
			}
			filmRowsPanel.Children.Add(cards);
		}
	}

	private Border BuildFilmCard(VideoItem movie, bool focused)
	{
		Bitmap poster = GetFilmPosterBitmap(movie);
		Control artwork = poster != null
			? (Control)new Image { Source = poster, Stretch = Stretch.UniformToFill }
			: CenteredText("▶", 22, Accent, FontWeight.Bold);

		Grid cardContent = new Grid();
		cardContent.Children.Add(new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(54, Accent.R, Accent.G, Accent.B)),
			Child = artwork
		});
		// Título sobre uma faixa escura na base do card.
		StackPanel captionText = new StackPanel
		{
			Spacing = 1.0
		};
		Border caption = new Border
		{
			VerticalAlignment = VerticalAlignment.Bottom,
			Background = new SolidColorBrush(Color.FromArgb(205, 6, 9, 18)),
			Padding = new Thickness(9.0, 6.0),
			Child = captionText
		};
		TextBlock title = Text(movie.Title, 12.0, Colors.White, FontWeight.Bold);
		title.TextWrapping = TextWrapping.NoWrap;
		title.TextTrimming = TextTrimming.CharacterEllipsis;
		TextBlock meta = Text(movie.Metadata, 9.0, Color.FromRgb(171, 184, 204), FontWeight.Bold);
		meta.TextWrapping = TextWrapping.NoWrap;
		meta.TextTrimming = TextTrimming.CharacterEllipsis;
		captionText.Children.Add(title);
		captionText.Children.Add(meta);
		cardContent.Children.Add(caption);

		Border card = new Border
		{
			Width = 186.0,
			Height = 118.0,
			CornerRadius = new CornerRadius(14.0),
			BorderThickness = new Thickness(focused ? 2.0 : 1.0),
			BorderBrush = new SolidColorBrush(focused
				? Color.FromArgb(235, Accent.R, Accent.G, Accent.B)
				: Color.FromArgb(36, 255, 255, 255)),
			Background = new SolidColorBrush(Color.FromRgb(14, 18, 34)),
			ClipToBounds = true,
			Child = cardContent,
			Opacity = focused ? 1.0 : 0.82,
			ZIndex = focused ? 1 : 0,
			BoxShadow = focused
				? new BoxShadows(new BoxShadow
				{
					Color = Color.FromArgb(90, Accent.R, Accent.G, Accent.B),
					Blur = 20.0,
					OffsetY = 5.0
				})
				: default(BoxShadows)
		};
		if (focused)
		{
			// Card focado levemente ampliado, como nos serviços de streaming.
			card.RenderTransform = new ScaleTransform(1.05, 1.05);
			card.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
		}
		return card;
	}

	// ------------------------------------------------------------------ capas

	private Bitmap GetFilmPosterBitmap(VideoItem movie)
	{
		Bitmap local = GetPosterBitmap(movie.PosterPath);
		if (local != null)
		{
			return local;
		}
		return GetRemotePosterBitmap(movie.PosterUrl);
	}

	// -------------------------------------------------------------- navegação

	private void FocusFilm(int rowIndex, int column)
	{
		if (filmRows.Count == 0)
		{
			return;
		}
		filmRowIndex = Math.Clamp(rowIndex, 0, filmRows.Count - 1);
		FilmRow row = filmRows[filmRowIndex];
		row.Column = Math.Clamp(column, 0, Math.Max(0, row.Items.Count - 1));

		VideoItem movie = FocusedFilm;
		if (movie != null)
		{
			int index = videos.IndexOf(movie);
			if (index >= 0 && index != currentIndex)
			{
				// Mantém currentIndex/player sincronizados com o foco.
				// Para streaming, OpenVideo sem autoplay não abre o stream.
				OpenVideo(index, autoPlay: false);
			}
		}
		UpdateFilmBrowser();
	}

	private void HandleFilmButton(GamePadButton button)
	{
		switch (button)
		{
			case GamePadButton.DPadLeft:
				FocusFilm(filmRowIndex, CurrentFilmColumn() - 1);
				break;
			case GamePadButton.DPadRight:
				FocusFilm(filmRowIndex, CurrentFilmColumn() + 1);
				break;
			case GamePadButton.DPadUp:
				FocusFilm(filmRowIndex - 1, CurrentFilmColumn());
				break;
			case GamePadButton.DPadDown:
				FocusFilm(filmRowIndex + 1, CurrentFilmColumn());
				break;
			case GamePadButton.LeftShoulder:
				FocusFilm(filmRowIndex, CurrentFilmColumn() - FilmVisibleCards);
				break;
			case GamePadButton.RightShoulder:
				FocusFilm(filmRowIndex, CurrentFilmColumn() + FilmVisibleCards);
				break;
			case GamePadButton.A:
				ShowFilmDetails();
				break;
			case GamePadButton.Start:
				EnterPlayback();
				break;
			case GamePadButton.X:
				ShowFilmSearch();
				break;
			case GamePadButton.Y:
				CycleContentArea();
				break;
			case GamePadButton.B:
				SetContentArea(1);
				break;
		}
	}

	private int CurrentFilmColumn()
	{
		if (filmRows.Count == 0)
		{
			return 0;
		}
		return filmRows[Math.Clamp(filmRowIndex, 0, filmRows.Count - 1)].Column;
	}

	// --------------------------------------------------------------- detalhes

	private void ShowFilmDetails()
	{
		VideoItem movie = FocusedFilm;
		if (movie == null)
		{
			return;
		}
		filmDetailsArtwork.Source = GetFilmPosterBitmap(movie);
		filmDetailsTitle.Text = movie.Title;
		filmDetailsMeta.Text = movie.Metadata + "  ·  " + filmRows[filmRowIndex].Category.ToUpperInvariant();
		string[] lines = movie.Description.Split('\n');
		filmDetailsDescription.Text = lines[0];
		filmDetailsSource.Text = lines.Length > 1 ? string.Join("\n", lines.Skip(1)) : "";
		filmDetailsOverlay.IsVisible = true;
	}

	private void HideFilmDetails()
	{
		filmDetailsOverlay.IsVisible = false;
	}

	// ------------------------------------------------------------------ busca

	private void ShowFilmSearch()
	{
		filmSearchOverlay.IsVisible = true;
		UpdateFilmSearchResults();
		FocusHelper.Focus(filmKeyboard);
	}

	private void HideFilmSearch()
	{
		filmSearchOverlay.IsVisible = false;
		FocusHelper.Focus(this);
	}

	private static string NormalizeForSearch(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return "";
		}
		string decomposed = value.Normalize(NormalizationForm.FormD);
		StringBuilder builder = new StringBuilder(decomposed.Length);
		foreach (char c in decomposed)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				builder.Append(char.ToLowerInvariant(c));
			}
		}
		return builder.ToString();
	}

	private void UpdateFilmSearchResults()
	{
		string query = filmKeyboard.Text ?? "";
		filmSearchQuery.Text = query.Length == 0 ? "Digite para buscar…" : query;
		filmSearchResults.Clear();
		if (query.Trim().Length > 0)
		{
			string needle = NormalizeForSearch(query.Trim());
			foreach (VideoItem movie in streamingVideos)
			{
				if (NormalizeForSearch(movie.Title).Contains(needle))
				{
					filmSearchResults.Add(movie);
				}
			}
		}
		filmSearchIndex = Math.Clamp(filmSearchIndex, 0, Math.Max(0, filmSearchResults.Count - 1));
		filmSearchCount.Text = query.Trim().Length == 0
			? $"{streamingVideos.Count} FILMES NO CATÁLOGO"
			: $"{filmSearchResults.Count} RESULTADO{(filmSearchResults.Count == 1 ? "" : "S")}";
		RenderFilmSearchResults();
	}

	private void RenderFilmSearchResults()
	{
		filmSearchResultsPanel.Children.Clear();
		if (filmSearchResults.Count == 0)
		{
			filmSearchResultsPanel.Children.Add(Text(
				(filmKeyboard.Text ?? "").Trim().Length == 0
					? "Os resultados aparecem aqui enquanto você digita."
					: "Nenhum filme com esse título no catálogo.",
				14.0, Color.FromRgb(178, 190, 208)));
			return;
		}

		int start = Math.Clamp(filmSearchIndex - 3, 0, Math.Max(0, filmSearchResults.Count - FilmSearchVisibleResults));
		if (filmSearchIndex < start)
		{
			start = filmSearchIndex;
		}
		int end = Math.Min(filmSearchResults.Count, start + FilmSearchVisibleResults);
		for (int i = start; i < end; i++)
		{
			VideoItem movie = filmSearchResults[i];
			bool selected = i == filmSearchIndex;
			StackPanel line = new StackPanel
			{
				Spacing = 1.0
			};
			TextBlock title = Text(movie.Title, 16.0, Colors.White, FontWeight.Bold);
			title.TextWrapping = TextWrapping.NoWrap;
			title.TextTrimming = TextTrimming.CharacterEllipsis;
			TextBlock meta = Text(movie.Metadata + "  ·  " + (string.IsNullOrWhiteSpace(movie.Category) ? "Catálogo" : movie.Category),
				11.0, Color.FromRgb(171, 184, 204), FontWeight.Bold);
			meta.TextWrapping = TextWrapping.NoWrap;
			meta.TextTrimming = TextTrimming.CharacterEllipsis;
			line.Children.Add(title);
			line.Children.Add(meta);
			filmSearchResultsPanel.Children.Add(new Border
			{
				Background = new SolidColorBrush(selected
					? Color.FromArgb(64, Aqua.R, Aqua.G, Aqua.B)
					: Color.FromArgb(18, 255, 255, 255)),
				BorderBrush = new SolidColorBrush(selected
					? Color.FromArgb(200, Aqua.R, Aqua.G, Aqua.B)
					: Color.FromArgb(30, 255, 255, 255)),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(14.0, 8.0),
				Child = line
			});
		}
	}

	private void MoveFilmSearchSelection(int delta)
	{
		if (filmSearchResults.Count == 0)
		{
			return;
		}
		filmSearchIndex = Math.Clamp(filmSearchIndex + delta, 0, filmSearchResults.Count - 1);
		RenderFilmSearchResults();
	}

	private void ConfirmFilmSearchSelection()
	{
		if (filmSearchResults.Count == 0)
		{
			return;
		}
		VideoItem movie = filmSearchResults[Math.Clamp(filmSearchIndex, 0, filmSearchResults.Count - 1)];
		HideFilmSearch();
		for (int r = 0; r < filmRows.Count; r++)
		{
			int column = filmRows[r].Items.IndexOf(movie);
			if (column >= 0)
			{
				FocusFilm(r, column);
				ShowFilmDetails();
				return;
			}
		}
	}
}
