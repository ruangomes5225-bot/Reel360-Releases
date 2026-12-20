using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Adk360.Controls;
using Adk360.Input;
using Adk360.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Reel360;

public sealed partial class MainView : UserControl
{
	private static readonly string LibraryPath = Path.Combine(AppContext.BaseDirectory, "Library");

	private static readonly string ReelsPath = Path.Combine(LibraryPath, "Reels");

	private static readonly string[] VideoExtensions = new string[10] { ".mp4", ".m4v", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".ts", ".mpg", ".mpeg" };

	private static readonly string[] AudioExtensions = new string[1] { ".mp3" };

	private static readonly Regex QualitySuffix = new Regex("(?:[\\s._-]*\\[\\s*|[\\s._-]*\\(\\s*|[\\s._-]+)(?<label>2160p|1440p|1080p|720p|576p|480p|360p|240p|4k|uhd|fhd|hd|sd|high|medium|low)(?:[\\s._-]*(?<fps>24|25|30|50|60|120)\\s*(?:fps)?)?\\s*(?:\\]|\\))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	// Cache de capas com teto (LRU): no máximo MaxCachedPosters thumbnails.
	// Sem isso, centenas de capas decodificadas estouram a RAM do Xbox 360.
	private const int MaxCachedPosters = 48;

	private const int PosterDecodeWidth = 480;

	private static readonly Dictionary<string, Bitmap> PosterCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

	private static readonly LinkedList<string> PosterCacheOrder = new LinkedList<string>();

	private static readonly HashSet<string> PosterDownloadsInFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly HashSet<string> PosterDownloadsFailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly Color Accent = Color.FromRgb(byte.MaxValue, 68, 102);

	private static readonly Color Aqua = Color.FromRgb(102, 229, 239);

	private static readonly Color VideoAccent = Color.FromRgb(86, 206, 225);

	private static readonly Color MusicAccent = Color.FromRgb(174, 129, byte.MaxValue);

	private readonly List<VideoItem> videos;

	private readonly List<VideoItem> libraryVideos;

	private readonly List<VideoItem> reelsVideos;

	private readonly List<VideoItem> musicVideos;

	private readonly List<VideoItem> streamingVideos = new List<VideoItem>();

	private readonly List<Border> libraryRows = new List<Border>();

	private readonly List<Border> areaTabs = new List<Border>();

	private readonly List<Border> musicSubModeTabs = new List<Border>();

	private StackPanel musicSubModeBar;

	private readonly VideoView video = new VideoView
	{
		HorizontalAlignment = HorizontalAlignment.Stretch,
		VerticalAlignment = VerticalAlignment.Stretch
	};

	private readonly TextBlock heroTitle = Text("", 50.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock heroDescription = Text("", 18.0, Color.FromRgb(222, 228, 239));

	private readonly TextBlock heroCount = Text("", 15.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock modeBadge = Text("TRAILERS · LOCAL", 12.0, Aqua, FontWeight.Bold);

	private readonly TextBlock sectionTitle = Text("TRAILERS E VÍDEOS LOCAIS", 14.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock heroControls = Text("A  ASSISTIR AGORA     ↑ / ↓  ESCOLHER VÍDEO     Y  TROCAR ÁREA", 13.0, Color.FromRgb(210, 217, 229), FontWeight.Bold);

	private readonly TextBlock listHint = Text("Use ↑ e ↓ para navegar", 12.0, Color.FromRgb(166, 176, 194));

	private readonly TextBlock footerControls = Text("A  TELA CHEIA     LB/RB  TROCAR VÍDEO     B  SAIR", 12.0, Color.FromRgb(168, 177, 193), FontWeight.Bold);

	private readonly TextBlock libraryCount = Text("", 13.0, Color.FromRgb(183, 191, 204));

	private readonly TextBlock heroBadgeText = Text("SÓ SEU CONTEÚDO · SÓ ASSISTIR", 12.0, Accent, FontWeight.Bold);

	private readonly TextBlock featureEyebrow = Text("REEL360  ·  DESTAQUE", 10.0, Aqua, FontWeight.Bold);

	private readonly TextBlock featureHeadline = Text("Escolha o que assistir", 20.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock featureCaption = Text("Capas, detalhes e reprodução em tela cheia", 11.0, Color.FromRgb(220, 228, 242));

	private readonly TextBlock watchButtonText = Text("ASSISTIR AGORA", 16.0, Colors.White, FontWeight.Bold);

	private readonly Border modeBadgeFrame = new Border();

	private readonly Border heroBadgeFrame = new Border();

	private readonly Border listPanelFrame = new Border();

	private readonly Border watchButton = new Border();

	private readonly Image featuredArtwork = new Image
	{
		Stretch = Stretch.UniformToFill,
		Opacity = 0.72
	};

	private readonly Border filmFeatureCard = new Border
	{
		Height = 160.0,
		Background = new SolidColorBrush(Color.FromRgb(14, 18, 34)),
		BorderBrush = new SolidColorBrush(Color.FromArgb(115, 102, 229, 239)),
		BorderThickness = new Thickness(1.0),
		CornerRadius = new CornerRadius(18.0),
		Padding = new Thickness(0.0),
		BoxShadow = new BoxShadows(new BoxShadow
		{
			Color = Color.FromArgb(48, 102, 229, 239),
			Blur = 22.0,
			OffsetY = 5.0
		}),
		IsVisible = false,
		ClipToBounds = true
	};

	private readonly TextBlock playbackTitle = Text("", 22.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock playbackVersion = Text("", 13.0, Aqua, FontWeight.Bold);

	private readonly TextBlock playbackCount = Text("", 14.0, Color.FromRgb(215, 221, 232));

	private readonly TextBlock playbackState = Text("", 14.0, Color.FromRgb(215, 221, 232));

	private readonly TextBlock playbackControls = Text("", 11.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock qualitySwitchText = Text("", 11.0, Colors.White, FontWeight.Bold);

	private readonly Border qualityBadge = new Border();

	private readonly Border qualitySwitchButton = new Border
	{
		Background = new SolidColorBrush(Color.FromArgb(48, 102, 229, 239)),
		BorderBrush = new SolidColorBrush(Color.FromArgb(135, 102, 229, 239)),
		BorderThickness = new Thickness(1.0),
		CornerRadius = new CornerRadius(10.0),
		Padding = new Thickness(9.0, 6.0),
		VerticalAlignment = VerticalAlignment.Center,
		IsVisible = false
	};

	private readonly TextBlock playbackPosition = Text("00:00", 13.0, Color.FromRgb(215, 221, 232));

	private readonly TextBlock playbackDuration = Text("00:00", 13.0, Color.FromRgb(215, 221, 232));

	private readonly TextBlock playbackVolume = Text("VOLUME 100%", 12.0, Colors.White, FontWeight.Bold);

	private readonly ProgressBar playbackProgress = new ProgressBar
	{
		Minimum = 0.0,
		Maximum = 100.0,
		Height = 5.0,
		Background = new SolidColorBrush(Color.FromRgb(75, 79, 89)),
		Foreground = new SolidColorBrush(Accent)
	};

	private readonly ProgressBar volumeProgress = new ProgressBar
	{
		Minimum = 0.0,
		Maximum = 100.0,
		Height = 5.0,
		Width = 110.0,
		Background = new SolidColorBrush(Color.FromRgb(75, 79, 89)),
		Foreground = new SolidColorBrush(Aqua),
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly Grid homeOverlay;

	private readonly Grid homeShade;

	private readonly Grid playerHud;

	private readonly Grid updatePrompt;

	private readonly Grid exitPrompt;

	private readonly TextBlock updateHeadline = Text("ATUALIZAÇÃO DISPONÍVEL", 22.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock updateMessage = Text("", 15.0, Color.FromRgb(215, 221, 232));

	private readonly TextBlock updateAction = Text("A  ATUALIZAR     ·     B  AGORA NÃO", 13.0, Aqua, FontWeight.Bold);

	private readonly TextBlock updateProgressLabel = Text("", 13.0, Aqua, FontWeight.Bold);

	private readonly TextBlock exitMessage = Text("Tem certeza que deseja sair do Reel360?", 18.0, Color.FromRgb(215, 221, 232));

	private readonly TextBlock exitAction = Text("A  SIM     ·     B  NÃO", 14.0, Aqua, FontWeight.Bold);

	private readonly ProgressBar updateProgress = new ProgressBar
	{
		Minimum = 0.0,
		Maximum = 100.0,
		Height = 11.0,
		Background = new SolidColorBrush(Color.FromRgb(49, 55, 71)),
		Foreground = new SolidColorBrush(Accent),
		IsVisible = false
	};

	private readonly ScrollViewer libraryScroller = new ScrollViewer
	{
		MaxHeight = 130.0,
		HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
		VerticalScrollBarVisibility = ScrollBarVisibility.Hidden
	};

	private MediaPlayer player;

	private int currentIndex;

	private int libraryIndex;

	private int reelsIndex;

	private int musicIndex;

	private int streamingIndex;

	private int mediaRequestId;

	private bool loading;

	private bool playWhenReady;

	private bool playbackFailed;

	private bool playingMode;

	private bool reelsMode;

	private bool musicMode;

	// Submodos dentro da área MÚSICA: 0 OUVIR · 1 KARAOKÊ · 2 BALADA.
	// karaokeMode/partyMode (PartyKaraoke.cs) espelham o submodo ativo;
	// musicMode continua true nos três, pois a área é sempre MÚSICA.
	private int musicSubMode;

	private bool streamingMode;

	private bool streamingCatalogBusy = true;

	private string streamingStatus = "Internet Archive · filme inicial gratuito · domínio público";

	private bool updateBusy;

	private bool updateInstalled;

	private bool updateCheckFailed;

	private bool muted;

	private bool switchingVariant;

	private double volume = 1.0;

	private DateTime lastVolumeAdjustment = DateTime.MinValue;

	private Reel360Update pendingUpdate;

	private double hudHideAt;

	// Áreas do botão Y: 0 REELS · 1 TRAILERS · 2 FILMES · 3 MÚSICA.
	// Karaokê e Balada são submodos de MÚSICA (musicSubMode), não áreas.
	private int CurrentAreaIndex
	{
		get
		{
			if (streamingMode)
			{
				return 2;
			}
			if (musicMode)
			{
				return 3;
			}
			return reelsMode ? 0 : 1;
		}
	}

	// Dentro de MÚSICA, o acento acompanha o submodo (Ouvir/Karaokê/Balada);
	// nas outras áreas, é o acento da área.
	private Color CurrentAccent => karaokeMode ? KaraokeAccent : (partyMode ? PartyAccent : AccentForArea(CurrentAreaIndex));

	public MainView()
	{
		libraryVideos = DiscoverVideos(LibraryPath);
		reelsVideos = DiscoverVideos(ReelsPath);
		musicVideos = DiscoverAudio(LibraryPath);
		karaokeVideos = DiscoverKaraoke();
		ShufflePartyPlaylist();
		videos = new List<VideoItem>(libraryVideos);
		homeShade = BuildHomeShade();
		homeOverlay = BuildHomeOverlay();
		filmOverlay = BuildFilmOverlay();
		filmDetailsOverlay = BuildFilmDetailsOverlay();
		filmSearchOverlay = BuildFilmSearchOverlay();
		karaokeOverlay = BuildKaraokeOverlay();
		partyOverlay = BuildPartyOverlay();
		playerHud = BuildPlayerHud();
		updatePrompt = BuildUpdatePrompt();
		exitPrompt = BuildExitPrompt();
		base.Content = BuildRoot();
		base.Focusable = true;
		FocusHelper.Focus(this);
		AddHandler(GamePad.ButtonDownEvent, OnButtonDown);
		AddHandler(GamePad.TriggerMovedEvent, OnTriggerMoved);
		XboxApp.Frame += UpdateStatus;
		UpdateHomeDetails();
		OpenVideo(0, autoPlay: false);
		LoadStreamingCatalogAsync();
		CheckForUpdatesAsync();
	}

	private static TextBlock Text(string value, double size, Color color, FontWeight weight = FontWeight.Normal)
	{
		return new TextBlock
		{
			Text = value,
			FontSize = size,
			Foreground = new SolidColorBrush(color),
			FontWeight = weight,
			TextWrapping = TextWrapping.Wrap,
			VerticalAlignment = VerticalAlignment.Center
		};
	}

	private static TextBlock CenteredText(string value, double size, Color color, FontWeight weight = FontWeight.Normal)
	{
		TextBlock textBlock = Text(value, size, color, weight);
		textBlock.HorizontalAlignment = HorizontalAlignment.Center;
		textBlock.TextAlignment = TextAlignment.Center;
		return textBlock;
	}

	private Control BuildRoot()
	{
		Grid obj = new Grid
		{
			Background = Brushes.Black,
			Children = 
			{
				(Control)video,
				(Control)homeShade,
				(Control)homeOverlay
			}
		};
		obj.Children.Add(filmOverlay);
		obj.Children.Add(filmDetailsOverlay);
		obj.Children.Add(filmSearchOverlay);
		obj.Children.Add(karaokeOverlay);
		obj.Children.Add(partyOverlay);
		playerHud.IsVisible = false;
		obj.Children.Add(playerHud);
		updatePrompt.IsVisible = false;
		obj.Children.Add(updatePrompt);
		exitPrompt.IsVisible = false;
		obj.Children.Add(exitPrompt);
		return obj;
	}

	private Grid BuildHomeShade()
	{
		return new Grid
		{
			Children = 
			{
				(Control)new Border
				{
					Background = new SolidColorBrush(Color.FromArgb(24, 42, 104, 135))
				},
				(Control)new Border
				{
					Background = new SolidColorBrush(Color.FromArgb(52, 5, 8, 16))
				},
				(Control)new Border
				{
					Background = HorizontalGradient()
				},
				(Control)new Border
				{
					Background = VerticalGradient()
				}
			}
		};
	}

	private static LinearGradientBrush HorizontalGradient()
	{
		return new LinearGradientBrush
		{
			StartPoint = new RelativePoint(0.0, 0.5, RelativeUnit.Relative),
			EndPoint = new RelativePoint(1.0, 0.5, RelativeUnit.Relative),
			GradientStops = new GradientStops
			{
				new GradientStop(Color.FromArgb(166, 6, 9, 18), 0.0),
				new GradientStop(Color.FromArgb(98, 8, 11, 21), 0.48),
				new GradientStop(Color.FromArgb(18, 8, 11, 21), 1.0)
			}
		};
	}

	private static LinearGradientBrush VerticalGradient()
	{
		return new LinearGradientBrush
		{
			StartPoint = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
			EndPoint = new RelativePoint(0.5, 1.0, RelativeUnit.Relative),
			GradientStops = new GradientStops
			{
				new GradientStop(Color.FromArgb(72, 4, 6, 12), 0.0),
				new GradientStop(Color.FromArgb(0, 4, 6, 12), 0.38),
				new GradientStop(Color.FromArgb(62, 4, 6, 12), 1.0)
			}
		};
	}

	private Grid BuildHomeOverlay()
	{
		Grid obj = new Grid
		{
			Margin = new Thickness(52.0, 24.0, 52.0, 20.0),
			RowDefinitions = new RowDefinitions("66,*,52")
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
			VerticalAlignment = VerticalAlignment.Center
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(Text("REEL", 30.0, Colors.White, FontWeight.Bold));
		stackPanel.Children.Add(Text("360", 30.0, Accent, FontWeight.Bold));
		stackPanel.Children.Add(new Border
		{
			Width = 1.0,
			Height = 28.0,
			Background = new SolidColorBrush(Color.FromArgb(100, 225, 232, 245)),
			Margin = new Thickness(8.0, 0.0)
		});
		stackPanel.Children.Add(Text("PLAYER\nREEL360", 10.0, Color.FromRgb(176, 190, 211), FontWeight.Bold));
		grid.Children.Add(stackPanel);
		Grid.SetColumn(stackPanel, 0);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 12.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		modeBadgeFrame.Background = new SolidColorBrush(Color.FromArgb(48, Aqua.R, Aqua.G, Aqua.B));
		modeBadgeFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(105, Aqua.R, Aqua.G, Aqua.B));
		modeBadgeFrame.BorderThickness = new Thickness(1.0);
		modeBadgeFrame.CornerRadius = new CornerRadius(16.0);
		modeBadgeFrame.Padding = new Thickness(12.0, 7.0);
		modeBadgeFrame.HorizontalAlignment = HorizontalAlignment.Left;
		modeBadgeFrame.Child = modeBadge;
		stackPanel2.Children.Add(modeBadgeFrame);
		stackPanel2.Children.Add(Chip("VERSÃO 0.4.0", Color.FromRgb(221, 228, 241)));
		grid.Children.Add(stackPanel2);
		Grid.SetColumn(stackPanel2, 2);
		Control control = BuildAreaTabs();
		grid.Children.Add(control);
		Grid.SetColumn(control, 1);
		obj.Children.Add(grid);
		Grid.SetRow(grid, 0);
		Grid grid2 = new Grid
		{
			RowDefinitions = new RowDefinitions("*,220"),
			RowSpacing = 12.0
		};
		Grid grid3 = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("1.12*,0.88*"),
			ColumnSpacing = 28.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		StackPanel stackPanel3 = new StackPanel
		{
			Spacing = 10.0,
			VerticalAlignment = VerticalAlignment.Center,
			MaxWidth = 690.0
		};
		heroTitle.FontSize = 42.0;
		heroDescription.FontSize = 16.0;
		heroBadgeFrame.Background = new SolidColorBrush(Color.FromArgb(42, Accent.R, Accent.G, Accent.B));
		heroBadgeFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(115, Accent.R, Accent.G, Accent.B));
		heroBadgeFrame.BorderThickness = new Thickness(1.0);
		heroBadgeFrame.CornerRadius = new CornerRadius(16.0);
		heroBadgeFrame.Padding = new Thickness(12.0, 7.0);
		heroBadgeFrame.HorizontalAlignment = HorizontalAlignment.Left;
		heroBadgeFrame.Child = heroBadgeText;
		stackPanel3.Children.Add(heroBadgeFrame);
		stackPanel3.Children.Add(BuildMusicSubModeTabs());
		stackPanel3.Children.Add(heroTitle);
		stackPanel3.Children.Add(heroDescription);
		stackPanel3.Children.Add(heroCount);
		stackPanel3.Children.Add(BuildWatchButton());
		stackPanel3.Children.Add(heroControls);
		grid3.Children.Add(stackPanel3);
		Grid.SetColumn(stackPanel3, 0);
		filmFeatureCard.Height = 300.0;
		grid3.Children.Add(BuildFilmFeatureCard());
		Grid.SetColumn(filmFeatureCard, 1);
		grid2.Children.Add(grid3);
		Grid.SetRow(grid3, 0);
		listPanelFrame.Background = new SolidColorBrush(Color.FromArgb(222, 10, 14, 26));
		listPanelFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(76, Aqua.R, Aqua.G, Aqua.B));
		listPanelFrame.BorderThickness = new Thickness(1.0);
		listPanelFrame.CornerRadius = new CornerRadius(22.0);
		listPanelFrame.Padding = new Thickness(12.0);
		listPanelFrame.BoxShadow = new BoxShadows(new BoxShadow
		{
			Color = Color.FromArgb(72, 0, 0, 0),
			Blur = 26.0,
			OffsetY = 8.0
		});
		StackPanel stackPanel4 = new StackPanel
		{
			Spacing = 8.0
		};
		Grid grid4 = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto")
		};
		grid4.Children.Add(sectionTitle);
		grid4.Children.Add(libraryCount);
		Grid.SetColumn(libraryCount, 1);
		stackPanel4.Children.Add(grid4);
		stackPanel4.Children.Add(new Border
		{
			Height = 1.0,
			Background = new SolidColorBrush(Color.FromArgb(76, 232, 239, 249))
		});
		libraryScroller.MaxHeight = 130.0;
		libraryScroller.Content = BuildLibraryRows();
		stackPanel4.Children.Add(libraryScroller);
		stackPanel4.Children.Add(listHint);
		listPanelFrame.Child = stackPanel4;
		grid2.Children.Add(listPanelFrame);
		Grid.SetRow(listPanelFrame, 1);
		obj.Children.Add(grid2);
		Grid.SetRow(grid2, 1);
		Grid grid5 = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto"),
			VerticalAlignment = VerticalAlignment.Center
		};
		grid5.Children.Add(Text("REEL360  /  SUA COLEÇÃO LOCAL\nFeito com Xbox360ADK — github.com/Digiex/Xbox360ADK", 10.0, Color.FromRgb(164, 176, 195), FontWeight.Bold));
		grid5.Children.Add(footerControls);
		Grid.SetColumn(grid5.Children[1], 1);
		obj.Children.Add(grid5);
		Grid.SetRow(grid5, 2);
		return obj;
	}

	private Control BuildAreaTabs()
	{
		string[] array = new string[4] { "REELS", "TRAILERS", "FILMES", "MÚSICA" };
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 5.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		areaTabs.Clear();
		for (int i = 0; i < array.Length; i++)
		{
			TextBlock textBlock = Text(array[i], 11.0, Colors.White, FontWeight.Bold);
			textBlock.HorizontalAlignment = HorizontalAlignment.Center;
			Border item = new Border
			{
				Padding = new Thickness(10.0, 8.0),
				CornerRadius = new CornerRadius(12.0),
				BorderThickness = new Thickness(1.0),
				Child = textBlock,
				Tag = i
			};
			areaTabs.Add(item);
			stackPanel.Children.Add(item);
		}
		UpdateAreaTabs();
		return stackPanel;
	}

	private static Color AccentForArea(int areaIndex)
	{
		return areaIndex switch
		{
			0 => Accent,
			1 => VideoAccent,
			2 => Accent,
			_ => MusicAccent,
		};
	}

	private static Color Dim(Color color, double factor)
	{
		return Color.FromRgb((byte)((double)(int)color.R * factor), (byte)((double)(int)color.G * factor), (byte)((double)(int)color.B * factor));
	}

	private static LinearGradientBrush AccentGradient(Color color)
	{
		return new LinearGradientBrush
		{
			StartPoint = new RelativePoint(0.0, 0.5, RelativeUnit.Relative),
			EndPoint = new RelativePoint(1.0, 0.5, RelativeUnit.Relative),
			GradientStops = new GradientStops
			{
				new GradientStop(color, 0.0),
				new GradientStop(Dim(color, 0.78), 1.0)
			}
		};
	}

	private void UpdateAreaTabs()
	{
		int currentAreaIndex = CurrentAreaIndex;
		for (int i = 0; i < areaTabs.Count; i++)
		{
			bool flag = i == currentAreaIndex;
			Color color = (i == 3 && flag) ? CurrentAccent : AccentForArea(i);
			areaTabs[i].Background = new SolidColorBrush(flag ? Color.FromArgb(86, color.R, color.G, color.B) : Color.FromArgb(15, color.R, color.G, color.B));
			areaTabs[i].BorderBrush = new SolidColorBrush(flag ? Color.FromArgb(210, color.R, color.G, color.B) : Color.FromArgb(38, color.R, color.G, color.B));
			if (areaTabs[i].Child is TextBlock textBlock)
			{
				textBlock.Foreground = new SolidColorBrush(flag ? Colors.White : Color.FromRgb(176, 187, 205));
			}
		}
	}

	// Seletor de submodos da área MÚSICA (Ouvir/Karaokê/Balada), trocável
	// com LB/RB na tela inicial da área. Só aparece dentro de MÚSICA.
	private Control BuildMusicSubModeTabs()
	{
		string[] labels = new string[3] { "OUVIR", "KARAOKÊ", "BALADA" };
		musicSubModeBar = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			IsVisible = false
		};
		musicSubModeBar.Children.Add(Text("MÚSICA", 11.0, Color.FromRgb(176, 187, 205), FontWeight.Bold));
		musicSubModeTabs.Clear();
		for (int i = 0; i < labels.Length; i++)
		{
			TextBlock textBlock = Text(labels[i], 11.0, Colors.White, FontWeight.Bold);
			textBlock.HorizontalAlignment = HorizontalAlignment.Center;
			Border item = new Border
			{
				Padding = new Thickness(12.0, 7.0),
				CornerRadius = new CornerRadius(12.0),
				BorderThickness = new Thickness(1.0),
				Child = textBlock,
				Tag = i
			};
			musicSubModeTabs.Add(item);
			musicSubModeBar.Children.Add(item);
		}
		musicSubModeBar.Children.Add(Text("LB / RB  TROCAR MODO", 11.0, Color.FromRgb(176, 187, 205), FontWeight.Bold));
		UpdateMusicSubModeTabs();
		return musicSubModeBar;
	}

	private void UpdateMusicSubModeTabs()
	{
		if (musicSubModeBar == null)
		{
			return;
		}
		musicSubModeBar.IsVisible = musicMode;
		Color[] accents = new Color[3] { MusicAccent, KaraokeAccent, PartyAccent };
		for (int i = 0; i < musicSubModeTabs.Count; i++)
		{
			bool flag = i == musicSubMode;
			Color color = accents[i];
			musicSubModeTabs[i].Background = new SolidColorBrush(flag ? Color.FromArgb(96, color.R, color.G, color.B) : Color.FromArgb(15, color.R, color.G, color.B));
			musicSubModeTabs[i].BorderBrush = new SolidColorBrush(flag ? Color.FromArgb(220, color.R, color.G, color.B) : Color.FromArgb(38, color.R, color.G, color.B));
			if (musicSubModeTabs[i].Child is TextBlock textBlock)
			{
				textBlock.Foreground = new SolidColorBrush(flag ? Colors.White : Color.FromRgb(176, 187, 205));
			}
		}
	}

	private static Border Chip(string label, Color color)
	{
		TextBlock child = Text(label, 12.0, color, FontWeight.Bold);
		return new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(54, color.R, color.G, color.B)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(115, color.R, color.G, color.B)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(16.0),
			Padding = new Thickness(12.0, 7.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			Child = child
		};
	}

	private Control BuildWatchButton()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 13.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new Border
		{
			Width = 34.0,
			Height = 34.0,
			Background = new SolidColorBrush(Color.FromArgb(72, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			CornerRadius = new CornerRadius(9.0),
			Child = CenteredText("A", 18.0, Colors.White, FontWeight.Bold)
		});
		stackPanel.Children.Add(watchButtonText);
		watchButton.Background = AccentGradient(CurrentAccent);
		watchButton.CornerRadius = new CornerRadius(14.0);
		watchButton.Padding = new Thickness(20.0, 13.0);
		watchButton.HorizontalAlignment = HorizontalAlignment.Left;
		watchButton.Margin = new Thickness(0.0, 8.0, 0.0, 2.0);
		watchButton.Child = stackPanel;
		watchButton.BoxShadow = new BoxShadows(new BoxShadow
		{
			Color = Color.FromArgb(92, CurrentAccent.R, CurrentAccent.G, CurrentAccent.B),
			Blur = 28.0,
			OffsetY = 6.0
		});
		return watchButton;
	}

	private Control BuildFilmFeatureCard()
	{
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto")
		};
		grid.Children.Add(new Border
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
		grid.Children.Add(featuredArtwork);
		grid.Children.Add(new Border
		{
			Background = new LinearGradientBrush
			{
				StartPoint = new RelativePoint(0.0, 0.5, RelativeUnit.Relative),
				EndPoint = new RelativePoint(1.0, 0.5, RelativeUnit.Relative),
				GradientStops = new GradientStops
				{
					new GradientStop(Color.FromArgb(208, 6, 9, 18), 0.0),
					new GradientStop(Color.FromArgb(118, 8, 11, 21), 0.62),
					new GradientStop(Color.FromArgb(20, 8, 11, 21), 1.0)
				}
			}
		});
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 6.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(19.0, 10.0)
		};
		stackPanel.Children.Add(featureEyebrow);
		stackPanel.Children.Add(featureHeadline);
		stackPanel.Children.Add(featureCaption);
		grid.Children.Add(stackPanel);
		Border border = new Border
		{
			Width = 50.0,
			Height = 50.0,
			Margin = new Thickness(0.0, 0.0, 18.0, 0.0),
			CornerRadius = new CornerRadius(25.0),
			Background = new SolidColorBrush(Color.FromArgb(105, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(120, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderThickness = new Thickness(1.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Child = CenteredText("▶", 21.0, Colors.White, FontWeight.Bold)
		};
		Grid.SetColumn(border, 1);
		grid.Children.Add(border);
		filmFeatureCard.Child = grid;
		return filmFeatureCard;
	}

	private Control BuildLibraryRows()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 12.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		libraryRows.Clear();
		Color currentAccent = CurrentAccent;
		for (int i = 0; i < videos.Count; i++)
		{
			int num = i;
			VideoItem videoItem = videos[i];
			string value = (videoItem.IsStreaming ? videoItem.Metadata : (karaokeMode ? videoItem.Metadata : (partyMode ? "MÚSICA  ·  BALADA  ·  PLAYLIST ALEATÓRIA" : (musicMode ? "MP3  ·  BIBLIOTECA LOCAL" : (reelsMode ? ((videoItem.Variants.Count > 1) ? $"REEL  ·  {videoItem.Variants.Count} VERSÕES" : "REEL  ·  CLIPE LOCAL") : ((videoItem.Variants.Count > 1) ? $"VÍDEO LOCAL  ·  {videoItem.Variants.Count} VERSÕES" : ("VÍDEO LOCAL  ·  " + videoItem.SelectedVariant.Label.ToUpperInvariant())))))));
			TextBlock textBlock = Text(videoItem.Title, 12.0, Colors.White, FontWeight.Bold);
			textBlock.TextWrapping = TextWrapping.NoWrap;
			textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
			Bitmap posterBitmap = GetPosterBitmap(videoItem.PosterPath);
			Control child = ((posterBitmap == null) ? ((Control)CenteredText(videoItem.IsAudio ? "♫" : (videoItem.IsStreaming ? "▶" : (reelsMode ? "REEL" : (i + 1).ToString("00"))), (videoItem.IsAudio || videoItem.IsStreaming) ? 17 : 11, currentAccent, FontWeight.Bold)) : ((Control)new Image
			{
				Source = posterBitmap,
				Stretch = Stretch.UniformToFill
			}));
			Border item = new Border
			{
				Height = 70.0,
				CornerRadius = new CornerRadius(12.0),
				BorderBrush = new SolidColorBrush(Color.FromArgb(55, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				BorderThickness = new Thickness(1.0),
				ClipToBounds = true,
				Background = new SolidColorBrush(Color.FromArgb(54, currentAccent.R, currentAccent.G, currentAccent.B)),
				Child = child
			};
			TextBlock textBlock2 = Text(value, 10.0, Color.FromRgb(171, 184, 204), FontWeight.Bold);
			textBlock2.TextWrapping = TextWrapping.NoWrap;
			textBlock2.TextTrimming = TextTrimming.CharacterEllipsis;
			Grid grid = new Grid
			{
				ColumnDefinitions = new ColumnDefinitions("*,Auto"),
				ColumnSpacing = 5.0
			};
			grid.Children.Add(textBlock);
			Border border = new Border
			{
				Width = 22.0,
				Height = 22.0,
				CornerRadius = new CornerRadius(8.0),
				Background = new SolidColorBrush(Color.FromArgb(42, currentAccent.R, currentAccent.G, currentAccent.B)),
				BorderBrush = new SolidColorBrush(Color.FromArgb(105, currentAccent.R, currentAccent.G, currentAccent.B)),
				BorderThickness = new Thickness(1.0),
				Child = CenteredText("A", 10.0, Colors.White, FontWeight.Bold)
			};
			grid.Children.Add(border);
			Grid.SetColumn(border, 1);
			StackPanel child2 = new StackPanel
			{
				Spacing = 4.0,
				Children = 
				{
					(Control)item,
					(Control)grid,
					(Control)textBlock2
				}
			};
			Border item2 = new Border
			{
				Width = 176.0,
				Padding = new Thickness(7.0),
				CornerRadius = new CornerRadius(14.0),
				BorderThickness = new Thickness(1.0),
				Child = child2,
				Tag = num,
				Background = new SolidColorBrush((num == currentIndex) ? Color.FromArgb(44, currentAccent.R, currentAccent.G, currentAccent.B) : Color.FromArgb(18, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				BorderBrush = new SolidColorBrush((num == currentIndex) ? Color.FromArgb(195, currentAccent.R, currentAccent.G, currentAccent.B) : Color.FromArgb(28, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				BoxShadow = ((num == currentIndex) ? new BoxShadows(new BoxShadow
				{
					Color = Color.FromArgb(42, currentAccent.R, currentAccent.G, currentAccent.B),
					Blur = 14.0,
					OffsetY = 3.0
				}) : default(BoxShadows))
			};
			libraryRows.Add(item2);
			stackPanel.Children.Add(item2);
		}
		if (videos.Count == 0)
		{
			string title = ((!streamingMode) ? (karaokeMode ? "Seu palco está esperando" : (partyMode ? "A balada precisa de músicas" : (reelsMode ? "Seu feed está pronto para novos clipes" : (musicMode ? "Sua biblioteca de música está vazia" : "Sua coleção está pronta para receber vídeos")))) : (streamingCatalogBusy ? "Preparando o catálogo" : "Catálogo indisponível"));
			string message = ((!streamingMode) ? (karaokeMode ? "Coloque MP3 em Reel360/Library/Karaoke/ e um .lrc de mesmo nome para a letra sincronizada." : (partyMode ? "Adicione arquivos MP3 à pasta Reel360/Library/ e a playlist aleatória monta sozinha." : (reelsMode ? "Adicione MP4 à pasta Reel360/Library/Reels/." : (musicMode ? "Adicione arquivos MP3 à pasta Reel360/Library/." : "Adicione trailers e vídeos à pasta Reel360/Library/.")))) : (streamingCatalogBusy ? "Carregando filmes gratuitos e capas." : streamingStatus));
			Border border2 = BuildEmptyStateCard((musicMode || karaokeMode || partyMode) ? "♫" : (streamingMode ? "▶" : "＋"), title, message, currentAccent);
			border2.Width = 470.0;
			border2.Height = 112.0;
			stackPanel.Children.Add(border2);
		}
		return stackPanel;
	}

	private Border BuildEmptyStateCard(string icon, string title, string message, Color accent)
	{
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("56,*"),
			ColumnSpacing = 14.0
		};
		grid.Children.Add(new Border
		{
			Width = 52.0,
			Height = 52.0,
			CornerRadius = new CornerRadius(16.0),
			Background = new SolidColorBrush(Color.FromArgb(38, accent.R, accent.G, accent.B)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(85, accent.R, accent.G, accent.B)),
			BorderThickness = new Thickness(1.0),
			Child = CenteredText(icon, 20.0, accent, FontWeight.Bold)
		});
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 6.0,
			VerticalAlignment = VerticalAlignment.Center,
			Children = 
			{
				(Control)Text(title, 15.0, Colors.White, FontWeight.Bold),
				(Control)Text(message, 12.0, Color.FromRgb(178, 190, 208))
			}
		};
		grid.Children.Add(stackPanel);
		Grid.SetColumn(stackPanel, 1);
		return new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(22, accent.R, accent.G, accent.B)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(62, accent.R, accent.G, accent.B)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(18.0),
			Padding = new Thickness(15.0),
			Child = grid
		};
	}

	private Grid BuildPlayerHud()
	{
		Grid obj = new Grid
		{
			Margin = new Thickness(44.0, 28.0, 44.0, 26.0),
			RowDefinitions = new RowDefinitions("Auto,*,Auto")
		};
		Border border = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(178, 5, 7, 12)),
			CornerRadius = new CornerRadius(15.0),
			Padding = new Thickness(19.0, 13.0),
			Child = new Grid
			{
				ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto")
			}
		};
		Grid obj2 = (Grid)border.Child;
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0
		};
		stackPanel.Children.Add(Text("REEL", 16.0, Colors.White, FontWeight.Bold));
		stackPanel.Children.Add(Text("360", 16.0, Accent, FontWeight.Bold));
		stackPanel.Children.Add(new Border
		{
			Width = 1.0,
			Height = 20.0,
			Background = new SolidColorBrush(Color.FromArgb(110, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			Margin = new Thickness(4.0, 0.0)
		});
		stackPanel.Children.Add(playbackTitle);
		obj2.Children.Add(stackPanel);
		obj2.Children.Add(playbackVersion);
		Grid.SetColumn(playbackVersion, 1);
		obj2.Children.Add(playbackCount);
		Grid.SetColumn(playbackCount, 2);
		obj.Children.Add(border);
		Grid.SetRow(border, 0);
		Border border2 = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(198, 5, 7, 12)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(45, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(18.0),
			Padding = new Thickness(20.0, 14.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Spacing = 9.0
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
			ColumnSpacing = 12.0
		};
		grid.Children.Add(playbackPosition);
		grid.Children.Add(playbackProgress);
		Grid.SetColumn(playbackProgress, 1);
		grid.Children.Add(playbackDuration);
		Grid.SetColumn(playbackDuration, 2);
		stackPanel2.Children.Add(grid);
		Grid grid2 = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
			ColumnSpacing = 13.0
		};
		grid2.Children.Add(playbackState);
		grid2.Children.Add(playbackVolume);
		Grid.SetColumn(playbackVolume, 1);
		grid2.Children.Add(volumeProgress);
		Grid.SetColumn(volumeProgress, 2);
		stackPanel2.Children.Add(grid2);
		qualityBadge.Background = new SolidColorBrush(CurrentAccent);
		qualityBadge.CornerRadius = new CornerRadius(7.0);
		qualityBadge.Padding = new Thickness(7.0, 4.0);
		qualityBadge.Child = CenteredText("START", 10.0, Colors.White, FontWeight.Bold);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel3.Children.Add(qualityBadge);
		stackPanel3.Children.Add(qualitySwitchText);
		qualitySwitchButton.Child = stackPanel3;
		Grid grid3 = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto"),
			ColumnSpacing = 10.0
		};
		grid3.Children.Add(playbackControls);
		grid3.Children.Add(qualitySwitchButton);
		Grid.SetColumn(qualitySwitchButton, 1);
		stackPanel2.Children.Add(grid3);
		border2.Child = stackPanel2;
		obj.Children.Add(border2);
		Grid.SetRow(border2, 2);
		return obj;
	}

	private Grid BuildUpdatePrompt()
	{
		Grid obj = new Grid
		{
			Background = new SolidColorBrush(Color.FromArgb(205, 2, 4, 10)),
			RowDefinitions = new RowDefinitions("*,Auto,*")
		};
		Border border = new Border
		{
			Width = 690.0,
			MaxWidth = 900.0,
			Background = new SolidColorBrush(Color.FromRgb(15, 19, 31)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(125, byte.MaxValue, 68, 102)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(22.0),
			Padding = new Thickness(30.0),
			BoxShadow = new BoxShadows(new BoxShadow
			{
				Color = Color.FromArgb(90, 0, 0, 0),
				Blur = 32.0,
				OffsetY = 8.0
			})
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 15.0
		};
		updateProgressLabel.IsVisible = false;
		stackPanel.Children.Add(Chip("REEL360  ·  ATUALIZAÇÃO OFICIAL", Accent));
		stackPanel.Children.Add(updateHeadline);
		stackPanel.Children.Add(updateMessage);
		stackPanel.Children.Add(updateProgressLabel);
		stackPanel.Children.Add(updateProgress);
		stackPanel.Children.Add(updateAction);
		border.Child = stackPanel;
		obj.Children.Add(border);
		Grid.SetRow(border, 1);
		return obj;
	}

	private Grid BuildExitPrompt()
	{
		Grid obj = new Grid
		{
			Background = new SolidColorBrush(Color.FromArgb(205, 2, 4, 10)),
			RowDefinitions = new RowDefinitions("*,Auto,*")
		};
		Border border = new Border
		{
			Width = 690.0,
			MaxWidth = 900.0,
			Background = new SolidColorBrush(Color.FromRgb(15, 19, 31)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(125, byte.MaxValue, 68, 102)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(22.0),
			Padding = new Thickness(30.0),
			BoxShadow = new BoxShadows(new BoxShadow
			{
				Color = Color.FromArgb(90, 0, 0, 0),
				Blur = 32.0,
				OffsetY = 8.0
			})
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 15.0
		};
		stackPanel.Children.Add(Chip("REEL360  ·  CONFIRMAR SAÍDA", Accent));
		stackPanel.Children.Add(exitMessage);
		stackPanel.Children.Add(exitAction);
		border.Child = stackPanel;
		obj.Children.Add(border);
		Grid.SetRow(border, 1);
		return obj;
	}

	private List<VideoItem> DiscoverVideos(string directory)
	{
		try
		{
			if (!Directory.Exists(directory))
			{
				Directory.CreateDirectory(directory);
			}
			List<(string Title, VideoVariant Variant)> source = (from path in Directory.EnumerateFiles(directory)
				where ((ReadOnlySpan<string>)VideoExtensions).Contains(Path.GetExtension(path), (IEqualityComparer<string>?)StringComparer.OrdinalIgnoreCase)
				select path).OrderBy<string, string>(Path.GetFileName, StringComparer.OrdinalIgnoreCase).Select(DescribeVideoFile).ToList();
			List<VideoItem> list = new List<VideoItem>();
			foreach (IGrouping<(string Title, bool IsAudio), (string Title, VideoVariant Variant)> item in from candidate in source
				group candidate by (Title: candidate.Title, IsAudio: candidate.Variant.IsAudio))
			{
				List<VideoVariant> list2 = (from candidate in item
					select candidate.Variant into variant
					orderby variant.QualityRank descending, variant.FrameRate descending
					select variant).ThenBy<VideoVariant, string>((VideoVariant variant) => variant.Label, StringComparer.OrdinalIgnoreCase).ThenBy<VideoVariant, string>((VideoVariant variant) => Path.GetFileName(variant.Path), StringComparer.OrdinalIgnoreCase).ToList();
				Dictionary<string, int> dictionary = list2.GroupBy<VideoVariant, string>((VideoVariant variant) => variant.Label, StringComparer.OrdinalIgnoreCase).ToDictionary<IGrouping<string, VideoVariant>, string, int>((IGrouping<string, VideoVariant> labels) => labels.Key, (IGrouping<string, VideoVariant> labels) => labels.Count(), StringComparer.OrdinalIgnoreCase);
				for (int num = 0; num < list2.Count; num++)
				{
					if (dictionary[list2[num].Label] > 1)
					{
						string text = Path.GetExtension(list2[num].Path).TrimStart('.').ToUpperInvariant();
						list2[num] = list2[num]with
						{
							Label = list2[num].Label + " · " + text
						};
					}
				}
				list.Add(new VideoItem(item.Key.Item1, list2, isStreaming: false, "", "", FindLocalPoster(list2[0].Path)));
			}
			return list.OrderBy<VideoItem, string>((VideoItem item) => item.Title, StringComparer.OrdinalIgnoreCase).ThenBy((VideoItem item) => item.IsAudio).ToList();
		}
		catch (Exception ex)
		{
			Console.WriteLine("Reel360: library scan failed: " + ex.Message);
			return new List<VideoItem>();
		}
	}

	private List<VideoItem> DiscoverAudio(string directory)
	{
		try
		{
			if (!Directory.Exists(directory))
			{
				Directory.CreateDirectory(directory);
			}
			return (from candidate in (from path in Directory.EnumerateFiles(directory)
					where ((ReadOnlySpan<string>)AudioExtensions).Contains(Path.GetExtension(path), (IEqualityComparer<string>?)StringComparer.OrdinalIgnoreCase)
					select path).OrderBy<string, string>(Path.GetFileName, StringComparer.OrdinalIgnoreCase).Select(DescribeVideoFile)
				select new VideoItem(candidate.Title, new List<VideoVariant> { candidate.Variant }, isStreaming: false, "", "", FindLocalPoster(candidate.Variant.Path))).ToList();
		}
		catch (Exception ex)
		{
			Console.WriteLine("Reel360: MP3 scan failed: " + ex.Message);
			return new List<VideoItem>();
		}
	}

	private static (string Title, VideoVariant Variant) DescribeVideoFile(string path)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
		if (Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
		{
			return (Title: fileNameWithoutExtension, Variant: new VideoVariant(path, "MP3", 0, 0, IsAudio: true));
		}
		Match match = QualitySuffix.Match(fileNameWithoutExtension);
		string text = (match.Success ? fileNameWithoutExtension.Substring(0, match.Index).TrimEnd(' ', '.', '_', '-', '[', '(') : fileNameWithoutExtension);
		if (string.IsNullOrWhiteSpace(text))
		{
			text = fileNameWithoutExtension;
			match = Match.Empty;
		}
		string text2 = (match.Success ? match.Groups["label"].Value.ToUpperInvariant() : "ORIGINAL");
		int result;
		int num = ((match.Success && int.TryParse(match.Groups["fps"].Value, out result)) ? result : 0);
		string label = ((num > 0) ? $"{text2} · {num} FPS" : text2);
		return (Title: text, Variant: new VideoVariant(path, label, QualityRank(text2), num));
	}

	private static int QualityRank(string label)
	{
		if (label.EndsWith("P", StringComparison.OrdinalIgnoreCase) && int.TryParse(label.Substring(0, label.Length - 1), out var result))
		{
			return result;
		}
		switch (label.ToUpperInvariant())
		{
		case "4K":
		case "UHD":
			return 2160;
		case "FHD":
		case "HIGH":
			return 1080;
		case "HD":
			return 720;
		case "MEDIUM":
			return 480;
		case "SD":
			return 480;
		case "LOW":
			return 360;
		default:
			return 0;
		}
	}

	private static string FindLocalPoster(string videoPath)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(videoPath);
		string text = Path.Combine("Assets", "Previews", fileNameWithoutExtension + ".jpg");
		if (!File.Exists(Path.Combine(AppContext.BaseDirectory, text)))
		{
			return string.Empty;
		}
		return text;
	}

	private static Bitmap GetPosterBitmap(string relativePath)
	{
		if (string.IsNullOrWhiteSpace(relativePath))
		{
			return null;
		}
		string path = (Path.IsPathRooted(relativePath) ? relativePath : Path.Combine(AppContext.BaseDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar)));
		if (!File.Exists(path))
		{
			return null;
		}
		string fullPath = Path.GetFullPath(path);
		if (TryGetCachedPoster(fullPath, out Bitmap cached))
		{
			return cached;
		}
		try
		{
			// Decode já em tamanho de thumbnail: a capa original pode ter
			// 720px+, mas na tela ela ocupa no máximo o hero.
			using FileStream stream = File.OpenRead(fullPath);
			Bitmap bitmap = Bitmap.DecodeToWidth(stream, PosterDecodeWidth);
			CachePoster(fullPath, bitmap);
			return bitmap;
		}
		catch (Exception ex)
		{
			Console.WriteLine("Reel360: could not load poster " + fullPath + ": " + ex.Message);
			return null;
		}
	}

	/// <summary>
	/// Capa remota (catálogo v2): retorna o thumbnail em cache ou dispara o
	/// download em segundo plano e retorna null (placeholder) por enquanto.
	/// Quando o download termina, a área FILMES é redesenhada se ainda estiver
	/// visível. Falhas são lembradas para não tentar de novo a cada frame.
	/// </summary>
	private Bitmap GetRemotePosterBitmap(string posterUrl)
	{
		if (string.IsNullOrWhiteSpace(posterUrl))
		{
			return null;
		}
		if (TryGetCachedPoster(posterUrl, out Bitmap cached))
		{
			return cached;
		}
		if (PosterDownloadsFailed.Contains(posterUrl) || !PosterDownloadsInFlight.Add(posterUrl))
		{
			return null;
		}
		Task.Run(async delegate
		{
			byte[] bytes = await StreamingService.DownloadPosterAsync(posterUrl);
			Bitmap bitmap = null;
			if (bytes != null)
			{
				try
				{
					using MemoryStream stream = new MemoryStream(bytes);
					bitmap = Bitmap.DecodeToWidth(stream, PosterDecodeWidth);
				}
				catch (Exception ex)
				{
					Console.WriteLine("Reel360: could not decode poster " + posterUrl + ": " + ex.Message);
				}
			}
			Dispatcher.UIThread.Post(delegate
			{
				PosterDownloadsInFlight.Remove(posterUrl);
				if (bitmap == null)
				{
					PosterDownloadsFailed.Add(posterUrl);
					return;
				}
				CachePoster(posterUrl, bitmap);
				if (streamingMode && !playingMode)
				{
					UpdateFilmBrowser();
					if (filmDetailsOverlay.IsVisible)
					{
						ShowFilmDetails();
					}
				}
			});
		});
		return null;
	}

	private static bool TryGetCachedPoster(string key, out Bitmap bitmap)
	{
		if (PosterCache.TryGetValue(key, out bitmap))
		{
			// Marca como recém-usada (LRU).
			PosterCacheOrder.Remove(key);
			PosterCacheOrder.AddLast(key);
			return true;
		}
		return false;
	}

	private static void CachePoster(string key, Bitmap bitmap)
	{
		PosterCache[key] = bitmap;
		PosterCacheOrder.Remove(key);
		PosterCacheOrder.AddLast(key);
		while (PosterCache.Count > MaxCachedPosters && PosterCacheOrder.First != null)
		{
			string oldest = PosterCacheOrder.First.Value;
			PosterCacheOrder.RemoveFirst();
			// Não chama Dispose: o bitmap pode ainda estar ligado a um Image
			// visível. Soltar a referência deixa o GC/native liberar depois.
			PosterCache.Remove(oldest);
		}
	}

	private void UpdateHomeDetails()
	{
		string value = (streamingMode ? "FILME" : (musicMode ? "FAIXA MP3" : (reelsMode ? "CLIPE" : "VÍDEO")));
		Color currentAccent = CurrentAccent;
		modeBadge.Text = (streamingMode ? "FILMES  ·  STREAMING GRATUITO" : (musicMode ? "MÚSICA  ·  OUVIR  ·  MP3 LOCAL" : (reelsMode ? "REELS  ·  LOCAL" : "TRAILERS  ·  LOCAL")));
		modeBadge.Foreground = new SolidColorBrush(currentAccent);
		modeBadgeFrame.Background = new SolidColorBrush(Color.FromArgb(42, currentAccent.R, currentAccent.G, currentAccent.B));
		modeBadgeFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(115, currentAccent.R, currentAccent.G, currentAccent.B));
		sectionTitle.Text = (streamingMode ? "CATÁLOGO DE CINEMA" : (musicMode ? "SUA COLEÇÃO DE MÚSICA" : (reelsMode ? "SEUS REELS" : "VÍDEOS E TRAILERS LOCAIS")));
		sectionTitle.Foreground = new SolidColorBrush(currentAccent);
		libraryCount.Foreground = new SolidColorBrush(Color.FromArgb(230, currentAccent.R, currentAccent.G, currentAccent.B));
		heroBadgeText.Text = (streamingMode ? "CLÁSSICOS · DOMÍNIO PÚBLICO" : (musicMode ? "OUVIR · MP3 LOCAL · LB/RB MUDA O MODO" : (reelsMode ? "FEED CURTO · LOCAL" : "SUA COLEÇÃO · SÓ ASSISTIR")));
		heroBadgeText.Foreground = new SolidColorBrush(currentAccent);
		heroBadgeFrame.Background = new SolidColorBrush(Color.FromArgb(38, currentAccent.R, currentAccent.G, currentAccent.B));
		heroBadgeFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(110, currentAccent.R, currentAccent.G, currentAccent.B));
		listPanelFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(74, currentAccent.R, currentAccent.G, currentAccent.B));
		filmFeatureCard.IsVisible = true;
		filmFeatureCard.BorderBrush = new SolidColorBrush(Color.FromArgb(120, currentAccent.R, currentAccent.G, currentAccent.B));
		filmFeatureCard.BoxShadow = new BoxShadows(new BoxShadow
		{
			Color = Color.FromArgb(54, currentAccent.R, currentAccent.G, currentAccent.B),
			Blur = 22.0,
			OffsetY = 5.0
		});
		featureEyebrow.Text = (streamingMode ? "REEL360  ·  CINEMA" : (musicMode ? "REEL360  ·  MÚSICA" : (reelsMode ? "REEL360  ·  REELS" : "REEL360  ·  SUA BIBLIOTECA")));
		featureEyebrow.Foreground = new SolidColorBrush(currentAccent);
		featureHeadline.Text = (streamingMode ? "Clássicos para redescobrir" : (musicMode ? "Sua trilha sonora" : (reelsMode ? "Clipes rápidos" : "Sua coleção em destaque")));
		featureCaption.Text = (streamingMode ? "Filmes com direitos e fontes identificados" : (musicMode ? "Faixas MP3 organizadas para ouvir" : (reelsMode ? "Vídeos curtos em uma área separada" : "Trailers, vídeos locais e versões disponíveis")));
		watchButtonText.Text = (musicMode ? "OUVIR AGORA" : "ASSISTIR AGORA");
		watchButton.IsVisible = videos.Count > 0;
		watchButton.Background = AccentGradient(currentAccent);
		watchButton.BoxShadow = new BoxShadows(new BoxShadow
		{
			Color = Color.FromArgb(78, currentAccent.R, currentAccent.G, currentAccent.B),
			Blur = 24.0,
			OffsetY = 5.0
		});
		heroControls.Text = (streamingMode ? "A  ASSISTIR FILME     ← / →  ESCOLHER     Y  TROCAR ÁREA" : (musicMode ? "A  OUVIR FAIXA     ← / →  ESCOLHER MÚSICA     LB/RB  MODO     Y  ÁREA" : (reelsMode ? "A  ASSISTIR CLIPE     ← / →  TROCAR CLIPE     Y  TROCAR ÁREA" : "A  ASSISTIR AGORA     ← / →  ESCOLHER VÍDEO     Y  TROCAR ÁREA")));
		listHint.Text = (streamingMode ? "← / → NAVEGAR  ·  A ABRIR FILME  ·  B VOLTAR" : (musicMode ? "← / → ESCOLHER FAIXA  ·  LB/RB OUVIR/KARAOKÊ/BALADA  ·  A OUVIR  ·  B VOLTAR" : (reelsMode ? "← / → ESCOLHER CLIPE  ·  A ASSISTIR  ·  B VOLTAR" : "← / → ESCOLHER VÍDEO  ·  A ASSISTIR  ·  Y TROCAR ÁREA")));
		footerControls.Text = (streamingMode ? "STREAMING  ·  USA INTERNET     Y  OUTRA ÁREA     B  VOLTAR" : (musicMode ? "MP3 LOCAL     LB/RB  MODO DE MÚSICA     Y  OUTRA ÁREA     B  VOLTAR" : (reelsMode ? "REELS LOCAIS     Y  OUTRA ÁREA     B  VOLTAR" : "VÍDEOS LOCAIS     Y  TROCAR ÁREA     ·     A  TELA CHEIA     ·     B  SAIR")));
		UpdateAreaTabs();
		UpdateMusicSubModeTabs();
		int num = videos.Sum((VideoItem item) => item.Variants.Count);
		libraryCount.Text = ((!streamingMode) ? (musicMode ? $"{videos.Count} FAIXAS MP3" : (reelsMode ? $"{videos.Count} CLIPES" : ((num == videos.Count) ? $"{videos.Count} VÍDEOS" : $"{videos.Count} TÍTULOS · {num} ARQUIVOS"))) : (streamingCatalogBusy ? "CARREGANDO..." : $"{videos.Count} FILMES ONLINE"));
		if (videos.Count == 0)
		{
			featuredArtwork.Source = null;
			featureCaption.Text = (streamingMode ? "O catálogo está sendo preparado" : (musicMode ? "Adicione MP3 à sua biblioteca local" : (reelsMode ? "Adicione clipes curtos à pasta Reels" : "Adicione vídeos à sua biblioteca local")));
			if (streamingMode)
			{
				heroTitle.Text = (streamingCatalogBusy ? "Preparando o cinema" : "Filmes em streaming");
				heroDescription.Text = (streamingCatalogBusy ? "Carregando o catálogo. O filme será recebido em trechos, sem guardar o arquivo completo no Xbox; a reprodução usa internet e dados." : (streamingStatus + " O filme completo não é salvo no Xbox; assistir ainda consome dados da internet."));
				heroCount.Text = (streamingCatalogBusy ? "CARREGANDO CATÁLOGO" : "0 FILMES ONLINE");
			}
			else if (musicMode)
			{
				heroTitle.Text = "Sua música, do seu jeito";
				heroDescription.Text = "Copie arquivos .mp3 para Reel360/Library/. Eles aparecem aqui, separados dos Reels e dos vídeos locais.";
				heroCount.Text = "0 FAIXAS MP3";
			}
			else if (reelsMode)
			{
				heroTitle.Text = "Seu feed de Reels";
				heroDescription.Text = "Coloque seus clipes em Reel360/Library/Reels/. Essa área continua separada da coleção local.";
				heroCount.Text = "0 CLIPES DISPONÍVEIS";
			}
			else
			{
				heroTitle.Text = "Sua coleção local";
				heroDescription.Text = "Adicione vídeos à pasta Reel360/Library/. Suas faixas MP3 e os Reels ficam em áreas separadas.";
				heroCount.Text = "0 VÍDEOS LOCAIS";
			}
			heroCount.Foreground = new SolidColorBrush(currentAccent);
		}
		else
		{
			currentIndex = Math.Clamp(currentIndex, 0, videos.Count - 1);
			VideoItem videoItem = videos[currentIndex];
			featuredArtwork.Source = GetPosterBitmap(videoItem.PosterPath);
			heroTitle.Text = videoItem.Title;
			featureCaption.Text = (videoItem.IsStreaming ? videoItem.Metadata : (musicMode ? "MP3 LOCAL  ·  A PARA TOCAR" : (reelsMode ? $"REEL LOCAL  ·  {videoItem.Variants.Count} {((videoItem.Variants.Count == 1) ? "CLIPE" : "VERSÕES")}" : $"VÍDEO LOCAL  ·  {videoItem.Variants.Count} {((videoItem.Variants.Count == 1) ? "VERSÃO" : "VERSÕES")}")));
			if (videoItem.IsStreaming)
			{
				string text = videoItem.Description.Split('\n')[0];
				heroDescription.Text = text + "  Pressione A para assistir; a reprodução usa internet e não salva o arquivo completo no Xbox.";
				heroControls.Text = "A  ASSISTIR FILME     ↑ / ↓  ESCOLHER FILME     Y  TROCAR ÁREA";
			}
			else if (musicMode)
			{
				heroDescription.Text = "Faixa MP3 da sua biblioteca. Pressione A para ouvir; durante a reprodução, use os controles para pausar, buscar e ajustar o volume.";
				heroControls.Text = "A  OUVIR AGORA     ↑ / ↓  ESCOLHER MÚSICA     LB/RB  MODO     Y  ÁREA";
			}
			else if (reelsMode)
			{
				heroDescription.Text = ((videoItem.Variants.Count > 1) ? $"{videoItem.Variants.Count} versões locais agrupadas. O próximo clipe começa sozinho ao terminar." : "Clipes curtos locais. O próximo começa sozinho ao terminar; use ↑ e ↓ para trocar.");
			}
			else
			{
				heroDescription.Text = ((videoItem.Variants.Count > 1) ? $"{videoItem.Variants.Count} versões locais agrupadas. Durante a reprodução, pressione START para alternar sem perder a posição." : "Vídeo local. Pressione A para abrir em tela cheia; essa área não mistura os MP3 nem os Reels.");
			}
			heroCount.Text = (videoItem.IsStreaming ? $"FILME {currentIndex + 1:00}  /  {videos.Count:00}     ·     {videoItem.Metadata}" : $"{value} {currentIndex + 1:00}  /  {videos.Count:00}     ·     {videoItem.Variants.Count} {((videoItem.Variants.Count == 1) ? "VERSÃO" : "VERSÕES")}");
			heroCount.Foreground = new SolidColorBrush(currentAccent);
		}
		if (karaokeMode || partyMode)
		{
			// Textos dos submodos de MÚSICA (Karaokê/Balada). O restante do método
			// trata a área Música/Ouvir; aqui só sobrescrevemos o que muda.
			if (karaokeMode)
			{
				modeBadge.Text = "MÚSICA  ·  KARAOKÊ  ·  LETRA .LRC";
				sectionTitle.Text = "MÚSICA  ·  SEU PALCO";
				heroBadgeText.Text = "CANTE JUNTO · SUAS MÚSICAS";
				featureEyebrow.Text = "REEL360  ·  MÚSICA  ·  KARAOKÊ";
				featureHeadline.Text = "Solta a voz";
				featureCaption.Text = "Letra linha a linha, do seu arquivo .lrc";
				watchButtonText.Text = "CANTAR AGORA";
				heroControls.Text = "A  CANTAR     ← / →  ESCOLHER MÚSICA     LB/RB  MODO     Y  ÁREA";
				listHint.Text = "← / → ESCOLHER MÚSICA  ·  LB/RB MODO DE MÚSICA  ·  A CANTAR  ·  B VOLTAR A OUVIR";
				footerControls.Text = "MP3 LOCAL + .LRC     LB/RB  MODO     Y  OUTRA ÁREA     B  OUVIR";
				libraryCount.Text = $"{videos.Count} MÚSICAS NO PALCO";
				if (videos.Count == 0)
				{
					heroTitle.Text = "Seu palco está esperando";
					heroDescription.Text = "Coloque suas músicas em Reel360/Library/Karaoke/ e, para a letra sincronizada, um arquivo .lrc com o mesmo nome da faixa (ex.: minha-musica.mp3 + minha-musica.lrc). MP3 da Library com .lrc ao lado também entram.";
					heroCount.Text = "0 MÚSICAS NO PALCO";
				}
				else
				{
					VideoItem item = videos[Math.Clamp(currentIndex, 0, videos.Count - 1)];
					heroDescription.Text = item.Description;
					heroCount.Text = $"MÚSICA {currentIndex + 1:00}  /  {videos.Count:00}     ·     {item.Metadata}";
				}
			}
			else
			{
				modeBadge.Text = "MÚSICA  ·  BALADA  ·  PLAYLIST ALEATÓRIA";
				sectionTitle.Text = "MÚSICA  ·  PISTA DE DANÇA";
				heroBadgeText.Text = "SÓ MP3 LOCAL · SEM PARAR";
				featureEyebrow.Text = "REEL360  ·  MÚSICA  ·  BALADA";
				featureHeadline.Text = "A festa é sua";
				featureCaption.Text = "Visual animado em tela cheia, faixa após faixa";
				watchButtonText.Text = "COMEÇAR A BALADA";
				heroControls.Text = "A  COMEÇAR     ← / →  ESCOLHER FAIXA     LB/RB  MODO     Y  ÁREA";
				listHint.Text = "← / → ESCOLHER FAIXA  ·  LB/RB MODO DE MÚSICA  ·  A COMEÇAR  ·  B VOLTAR A OUVIR";
				footerControls.Text = "PLAYLIST ALEATÓRIA     LB/RB  MODO     Y  OUTRA ÁREA     B  OUVIR";
				libraryCount.Text = $"{videos.Count} FAIXAS NA PISTA";
				if (videos.Count == 0)
				{
					heroTitle.Text = "A balada precisa de músicas";
					heroDescription.Text = "Adicione arquivos MP3 à pasta Reel360/Library/. A Balada monta uma playlist aleatória e contínua com eles, em tela cheia com visual animado.";
					heroCount.Text = "0 FAIXAS NA PISTA";
				}
				else
				{
					heroDescription.Text = "Playlist aleatória dos seus MP3, sem repetir até acabar — depois reembaralha e continua. O visual é animado por tempo (o player não expõe o nível do áudio).";
					heroCount.Text = $"FAIXA {currentIndex + 1:00}  /  {videos.Count:00}     ·     ORDEM ALEATÓRIA";
				}
			}
			heroCount.Foreground = new SolidColorBrush(currentAccent);
		}
		for (int num2 = 0; num2 < libraryRows.Count; num2++)
		{
			bool flag = num2 == currentIndex;
			libraryRows[num2].Background = new SolidColorBrush(flag ? Color.FromArgb(44, currentAccent.R, currentAccent.G, currentAccent.B) : Color.FromArgb(18, byte.MaxValue, byte.MaxValue, byte.MaxValue));
			libraryRows[num2].BorderBrush = new SolidColorBrush(flag ? Color.FromArgb(195, currentAccent.R, currentAccent.G, currentAccent.B) : Color.FromArgb(28, byte.MaxValue, byte.MaxValue, byte.MaxValue));
			libraryRows[num2].BoxShadow = (flag ? new BoxShadows(new BoxShadow
			{
				Color = Color.FromArgb(42, currentAccent.R, currentAccent.G, currentAccent.B),
				Blur = 14.0,
				OffsetY = 3.0
			}) : default(BoxShadows));
		}
		if (videos.Count > 0)
		{
			libraryScroller.Offset = new Vector(Math.Max(0, currentIndex * 188 - 470), 0.0);
		}
	}

	private async Task LoadStreamingCatalogAsync()
	{
		try
		{
			StreamingCatalogResult catalog = await StreamingService.LoadCatalogAsync();
			List<VideoItem> loadedMovies = catalog.Movies.Select(delegate(StreamingMovie movie)
			{
				Uri result;
				string text = (Uri.TryCreate(movie.SourceUrl, UriKind.Absolute, out result) ? result.Host : "fonte verificada");
				int? year = movie.Year;
				string text2 = ((!year.HasValue) ? "" : year.GetValueOrDefault().ToString());
				string text3 = ((movie.Rights == "public-domain") ? "DOMÍNIO PÚBLICO" : "AUTORIZADO");
				string metadata = string.Join(" · ", new string[3] { text2, text3, text }.Where((string value) => value.Length > 0));
				return new VideoItem(movie.Title, new List<VideoVariant>
				{
					new VideoVariant(movie.StreamUrl, "STREAMING", 0, 0)
				}, isStreaming: true, metadata, movie.Description + "\nFonte: " + movie.SourceUrl, movie.PosterPath, movie.Category, movie.PosterUrl);
			}).ToList();
			Avalonia.Threading.Dispatcher.UIThread.Post(delegate
			{
				streamingVideos.Clear();
				streamingVideos.AddRange(loadedMovies);
				streamingStatus = catalog.Message;
				streamingCatalogBusy = false;
				if (streamingMode)
				{
					RefreshStreamingArea();
				}
				else
				{
					UpdateHomeDetails();
				}
			});
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception error = ex2;
			Avalonia.Threading.Dispatcher.UIThread.Post(delegate
			{
				streamingStatus = "Não foi possível carregar o catálogo gratuito: " + error.GetBaseException().Message;
				streamingCatalogBusy = false;
				if (streamingMode)
				{
					RefreshStreamingArea();
				}
				else
				{
					UpdateHomeDetails();
				}
			});
		}
	}

	private void RefreshStreamingArea()
	{
		if (streamingMode && !playingMode)
		{
			videos.Clear();
			videos.AddRange(streamingVideos);
			RebuildFilmRows();
			VideoItem focused = FocusedFilm;
			currentIndex = ((focused != null) ? Math.Max(0, videos.IndexOf(focused)) : 0);
			UpdateHomeDetails();
			UpdateFilmBrowser();
			if (videos.Count > 0)
			{
				OpenVideo(currentIndex, autoPlay: false);
			}
			else if (player != null)
			{
				player.Ended -= OnVideoEnded;
				player.Failed -= OnVideoFailed;
				player.Dispose();
				player = null;
				video.Player = null;
			}
		}
	}

	private Task OpenVideo(int index, bool autoPlay)
	{
		mediaRequestId++;
		if (videos.Count == 0)
		{
			playWhenReady = false;
			return Task.CompletedTask;
		}
		currentIndex = (index + videos.Count) % videos.Count;
		playbackFailed = false;
		UpdateHomeDetails();
		UpdatePlaybackInfo();
		if (karaokeMode)
		{
			LoadKaraokeForCurrent();
		}
		if (partyMode)
		{
			UpdatePartyTrackInfo();
		}
		VideoItem videoItem = videos[currentIndex];
		playbackState.Text = ((!videoItem.IsStreaming) ? (videoItem.IsAudio ? "CARREGANDO FAIXA MP3" : "CARREGANDO PRÉVIA") : (autoPlay ? "CONECTANDO AO FILME PELO SERVIDOR" : "PRONTO · A PARA ASSISTIR"));
		playbackProgress.Value = 0.0;
		playbackPosition.Text = "00:00";
		playbackDuration.Text = "00:00";
		heroDescription.Text = (videoItem.IsStreaming ? "O Reel360 recebe o filme em blocos para reprodução, sem gravar o arquivo completo no Xbox." : (videoItem.IsAudio ? "A música está carregando. Você pode continuar navegando ou apertar A para ouvir assim que estiver pronta." : "A prévia está carregando. Você pode continuar navegando ou apertar A para assistir assim que estiver pronta."));
		playWhenReady = autoPlay;
		if (playingMode)
		{
			ShowHud();
		}
		if (loading)
		{
			return Task.CompletedTask;
		}
		return LoadSelectedVideoAsync();
	}

	private void UpdatePlaybackInfo()
	{
		if (videos.Count != 0)
		{
			VideoItem videoItem = videos[currentIndex];
			Color currentAccent = CurrentAccent;
			playbackTitle.Text = videoItem.Title;
			playbackCount.Text = $"{currentIndex + 1:00}  /  {videos.Count:00}";
			playbackVersion.Text = (videoItem.IsStreaming ? "STREAMING PELO SERVIDOR" : (videoItem.IsAudio ? "FAIXA · MP3" : (videoItem.SelectedVariant.Label.ToUpperInvariant() + ((videoItem.Variants.Count > 1) ? $"  {videoItem.SelectedVariantIndex + 1}/{videoItem.Variants.Count}" : string.Empty))));
			qualitySwitchButton.IsVisible = !videoItem.IsStreaming && !videoItem.IsAudio && videoItem.Variants.Count > 1;
			qualitySwitchText.Text = (qualitySwitchButton.IsVisible ? (videoItem.SelectedVariant.Label.ToUpperInvariant() + "  →  " + videoItem.Variants[(videoItem.SelectedVariantIndex + 1) % videoItem.Variants.Count].Label.ToUpperInvariant()) : string.Empty);
			playbackVersion.Foreground = new SolidColorBrush(currentAccent);
			playbackProgress.Foreground = new SolidColorBrush(currentAccent);
			volumeProgress.Foreground = new SolidColorBrush(currentAccent);
			qualityBadge.Background = new SolidColorBrush(currentAccent);
			qualitySwitchButton.Background = new SolidColorBrush(Color.FromArgb(42, currentAccent.R, currentAccent.G, currentAccent.B));
			qualitySwitchButton.BorderBrush = new SolidColorBrush(Color.FromArgb(120, currentAccent.R, currentAccent.G, currentAccent.B));
			playbackControls.Text = (karaokeMode ? "A  PAUSAR/RETOMAR   ·   ← →  ±10s   ·   LB/RB  FAIXA   ·   X  MUDO   ·   B  VOLTAR" : (partyMode ? "A  PAUSAR/RETOMAR   ·   LB/RB  FAIXA   ·   ← →  ±10s   ·   X  MUDO   ·   START  REEMBARALHAR   ·   B  SAIR" : (streamingMode ? "A  PAUSAR/RETOMAR   ·   ← →  ±10s   ·   LB/RB  ±30s   ·   ↑ ↓  FILME   ·   LT/RT  VOLUME   ·   X  MUDO   ·   Y  HUD   ·   B  TELA PRINCIPAL" : (reelsMode ? "A  PAUSAR/RETOMAR   ·   ← →  ±10s   ·   LB/RB  ±30s   ·   ↑ ↓  CLIPE   ·   LT/RT  VOLUME   ·   X  MUDO   ·   Y  HUD   ·   B  TELA PRINCIPAL" : (videoItem.IsAudio ? "A  PAUSAR/RETOMAR   ·   ← →  ±10s   ·   LB/RB  ±30s   ·   ↑ ↓  FAIXA   ·   LT/RT  VOLUME   ·   X  MUDO   ·   Y  HUD   ·   B  TELA PRINCIPAL" : "A  PAUSAR/RETOMAR   ·   ← →  ±10s   ·   LB/RB  ±30s   ·   ↑ ↓  VÍDEO   ·   LT/RT  VOLUME   ·   X  MUDO   ·   Y  HUD   ·   B  TELA PRINCIPAL")))));
		}
	}

	private async Task LoadSelectedVideoAsync()
	{
		loading = true;
		try
		{
			while (videos.Count > 0)
			{
				int requestId = mediaRequestId;
				int openingIndex = currentIndex;
				VideoItem selected = videos[openingIndex];
				MediaPlayer mediaPlayer = player;
				player = null;
				video.Player = null;
				if (mediaPlayer != null)
				{
					mediaPlayer.Ended -= OnVideoEnded;
					mediaPlayer.Failed -= OnVideoFailed;
					mediaPlayer.Dispose();
				}
				if (selected.IsStreaming && (!playWhenReady || !playingMode))
				{
					playbackState.Text = "PRONTO · A PARA ASSISTIR";
					playbackDuration.Text = "--:--";
					break;
				}
				MediaPlayer mediaPlayer3;
				try
				{
					MediaPlayer mediaPlayer2 = ((!selected.IsStreaming) ? (await MediaPlayer.OpenAsync(selected.SelectedVariant.Path)) : (await StreamingService.OpenAsync(selected.SelectedVariant.Path)));
					mediaPlayer3 = mediaPlayer2;
				}
				catch (Exception ex)
				{
					if (requestId != mediaRequestId || openingIndex != currentIndex || videos.Count == 0 || selected != videos[currentIndex])
					{
						continue;
					}
					string text = FormatPlaybackOpenError(ex);
					playbackState.Text = (selected.IsStreaming ? "NÃO FOI POSSÍVEL ABRIR O FILME" : "NÃO FOI POSSÍVEL ABRIR ESTE ARQUIVO");
					heroDescription.Text = text;
					playbackControls.Text = "DETALHE: " + text + "\nA  TENTAR NOVAMENTE  ·  B  VOLTAR";
					playbackFailed = true;
					playWhenReady = false;
					if (playingMode)
					{
						ShowHud();
						hudHideAt = double.PositiveInfinity;
					}
					Console.WriteLine("Reel360: could not open " + selected.SelectedVariant.Path + ": " + ex);
					break;
				}
				if (requestId != mediaRequestId || openingIndex != currentIndex || videos.Count == 0 || selected != videos[currentIndex])
				{
					mediaPlayer3.Dispose();
					continue;
				}
				player = mediaPlayer3;
				video.Player = mediaPlayer3;
				mediaPlayer3.Volume = (muted ? 0.0 : volume);
				UpdateVolumeDisplay();
				playbackFailed = false;
				mediaPlayer3.Ended += OnVideoEnded;
				mediaPlayer3.Failed += OnVideoFailed;
				TextBlock textBlock = playbackDuration;
				TimeSpan? duration = mediaPlayer3.Duration;
				object text2;
				if (duration.HasValue)
				{
					TimeSpan valueOrDefault = duration.GetValueOrDefault();
					text2 = FormatTime(valueOrDefault);
				}
				else
				{
					text2 = "--:--";
				}
				textBlock.Text = (string?)text2;
				bool num = playWhenReady && playingMode;
				playWhenReady = false;
				if (num)
				{
					mediaPlayer3.Play();
					playbackState.Text = "REPRODUZINDO";
					ShowHud();
				}
				else
				{
					playbackState.Text = (playingMode ? "PAUSADO  ·  A PARA RETOMAR" : "PRONTO PARA ASSISTIR");
				}
				break;
			}
		}
		finally
		{
			loading = false;
			UpdateHomeDetails();
		}
	}

	private static string FormatTime(TimeSpan value)
	{
		return $"{(int)value.TotalMinutes:00}:{value.Seconds:00}";
	}

	private static string FormatPlaybackOpenError(Exception error)
	{
		List<string> list = new List<string>();
		Exception ex = error;
		while (ex != null && list.Count < 3)
		{
			string text = ex.Message.Replace('\r', ' ').Replace('\n', ' ');
			if (text.Length > 105)
			{
				text = text.Substring(0, 102) + "...";
			}
			list.Add(ex.GetType().Name + ": " + text);
			ex = ex.InnerException;
		}
		return string.Join(" → ", list);
	}

	private void OnVideoEnded()
	{
		Avalonia.Threading.Dispatcher.UIThread.Post(delegate
		{
			if (HandlePartyKaraokeEnded())
			{
				return;
			}
			if (streamingMode)
			{
				playbackState.Text = "FILME ENCERRADO · A PARA REASSISTIR";
			}
			else
			{
				OpenVideo(currentIndex + 1, autoPlay: true);
			}
		});
	}

	private void OnVideoFailed()
	{
		Avalonia.Threading.Dispatcher.UIThread.Post(delegate
		{
			if (playingMode && player != null)
			{
				playbackFailed = true;
				playbackState.Text = (streamingMode ? "A LEITURA DO STREAM FOI INTERROMPIDA" : "ERRO AO LER O ARQUIVO");
				playbackControls.Text = "O player abriu, mas a leitura ou decodificação parou. Verifique a conexão/formato; A tenta de novo · B volta.";
				ShowHud();
				hudHideAt = double.PositiveInfinity;
			}
		});
	}

	private async Task SwitchVariantAsync()
	{
		if (!playingMode || videos.Count == 0)
		{
			return;
		}
		if (switchingVariant || loading || player == null)
		{
			playbackState.Text = "AGUARDE O VÍDEO CARREGAR";
			ShowHud();
			return;
		}
		VideoItem item = videos[currentIndex];
		if (item.Variants.Count < 2)
		{
			playbackState.Text = "SÓ EXISTE UMA VERSÃO LOCAL";
			ShowHud();
			return;
		}
		int previousIndex = item.SelectedVariantIndex;
		item.SelectedVariantIndex = (previousIndex + 1) % item.Variants.Count;
		MediaPlayer previous = player;
		TimeSpan position = TimeSpan.Zero;
		try
		{
			position = previous.Position;
		}
		catch (ObjectDisposedException)
		{
		}
		bool wasPlaying = previous.State == MediaState.Playing;
		switchingVariant = true;
		if (wasPlaying)
		{
			previous.Pause();
		}
		UpdatePlaybackInfo();
		playbackState.Text = "TROCANDO PARA " + item.SelectedVariant.Label.ToUpperInvariant() + "...";
		ShowHud();
		MediaPlayer replacement = null;
		try
		{
			replacement = await MediaPlayer.OpenAsync(item.SelectedVariant.Path);
			TimeSpan timeSpan = position;
			TimeSpan? duration = replacement.Duration;
			if (duration.HasValue)
			{
				TimeSpan valueOrDefault = duration.GetValueOrDefault();
				if (timeSpan > valueOrDefault)
				{
					timeSpan = valueOrDefault;
				}
			}
			if (timeSpan > TimeSpan.Zero)
			{
				replacement.Seek(timeSpan);
			}
			replacement.Volume = (muted ? 0.0 : volume);
			replacement.Ended += OnVideoEnded;
			replacement.Failed += OnVideoFailed;
			video.Player = replacement;
			player = replacement;
			TextBlock textBlock = playbackDuration;
			duration = replacement.Duration;
			object text;
			if (duration.HasValue)
			{
				TimeSpan valueOrDefault2 = duration.GetValueOrDefault();
				text = FormatTime(valueOrDefault2);
			}
			else
			{
				text = "--:--";
			}
			textBlock.Text = (string?)text;
			playbackPosition.Text = FormatTime(timeSpan);
			ProgressBar progressBar = playbackProgress;
			duration = replacement.Duration;
			double value;
			if (duration.HasValue)
			{
				TimeSpan valueOrDefault3 = duration.GetValueOrDefault();
				if (valueOrDefault3.TotalMilliseconds > 0.0)
				{
					value = Math.Clamp(timeSpan.TotalMilliseconds / valueOrDefault3.TotalMilliseconds * 100.0, 0.0, 100.0);
					goto IL_0368;
				}
			}
			value = 0.0;
			goto IL_0368;
			IL_0368:
			progressBar.Value = value;
			if (wasPlaying && playingMode)
			{
				replacement.Play();
				playbackState.Text = "REPRODUZINDO";
			}
			else
			{
				playbackState.Text = "PAUSADO  ·  A PARA RETOMAR";
			}
			UpdatePlaybackInfo();
			ShowHud();
			previous.Ended -= OnVideoEnded;
			previous.Failed -= OnVideoFailed;
			previous.Dispose();
		}
		catch (Exception ex2)
		{
			video.Player = previous;
			player = previous;
			if (replacement != null)
			{
				replacement.Ended -= OnVideoEnded;
				replacement.Failed -= OnVideoFailed;
				replacement.Dispose();
			}
			item.SelectedVariantIndex = previousIndex;
			UpdatePlaybackInfo();
			if (wasPlaying && playingMode)
			{
				previous.Play();
			}
			playbackState.Text = "VERSÃO INDISPONÍVEL · MANTIVE A ANTERIOR";
			ShowHud();
			Console.WriteLine("Reel360: could not switch variant: " + ex2);
		}
		finally
		{
			switchingVariant = false;
		}
	}

	private void OnButtonDown(object sender, GamePadButtonEventArgs e)
	{
		if (exitPrompt.IsVisible)
		{
			if (e.Button == GamePadButton.A)
			{
				XboxApp.Exit();
			}
			else if (e.Button == GamePadButton.B)
			{
				exitPrompt.IsVisible = false;
			}
		}
		else if (updatePrompt.IsVisible)
		{
			if (updateBusy)
			{
				return;
			}
			if (updateCheckFailed)
			{
				if (e.Button == GamePadButton.A)
				{
					updateCheckFailed = false;
					updateBusy = true;
					updateHeadline.Text = "VERIFICANDO ATUALIZAÇÕES";
					updateMessage.Text = "Consultando o canal do Reel360...";
					updateAction.Text = "AGUARDE...";
					CheckForUpdatesAsync(manualRetry: true);
				}
				else if (e.Button == GamePadButton.B)
				{
					updatePrompt.IsVisible = false;
				}
			}
			else if (updateInstalled)
			{
				if (e.Button == GamePadButton.A)
				{
					updateInstalled = false;
					Program.RequestRelaunch();
				}
				else if (e.Button == GamePadButton.B)
				{
					updateInstalled = false;
					XboxApp.Exit();
				}
			}
			else if (e.Button == GamePadButton.A)
			{
				InstallPendingUpdateAsync();
			}
			else if (e.Button == GamePadButton.B)
			{
				updatePrompt.IsVisible = false;
			}
		}
		else if (filmSearchOverlay.IsVisible)
		{
			// O teclado na tela (TileGrid) trata D-pad/A/X/Y e marca o evento
			// como handled, então aqui só chegam os botões que ele não usa.
			switch (e.Button)
			{
			case GamePadButton.B:
				HideFilmSearch();
				break;
			case GamePadButton.Start:
				ConfirmFilmSearchSelection();
				break;
			case GamePadButton.LeftShoulder:
				MoveFilmSearchSelection(-1);
				break;
			case GamePadButton.RightShoulder:
				MoveFilmSearchSelection(1);
				break;
			}
		}
		else if (filmDetailsOverlay.IsVisible)
		{
			switch (e.Button)
			{
			case GamePadButton.A:
			case GamePadButton.Start:
				HideFilmDetails();
				EnterPlayback();
				break;
			case GamePadButton.B:
				HideFilmDetails();
				break;
			}
		}
		else if (!playingMode && streamingMode)
		{
			// Área FILMES: navegação 2D por fileiras (ver FilmsView.cs).
			HandleFilmButton(e.Button);
		}
		else if (!playingMode)
		{
			switch (e.Button)
			{
			case GamePadButton.DPadUp:
			case GamePadButton.DPadLeft:
				SelectVideo(currentIndex - 1);
				break;
			case GamePadButton.DPadDown:
			case GamePadButton.DPadRight:
				SelectVideo(currentIndex + 1);
				break;
			case GamePadButton.LeftShoulder:
				// Em MÚSICA, LB/RB troca o submodo (Ouvir/Karaokê/Balada);
				// nas outras áreas, continua trocando o item.
				if (musicMode)
				{
					SetMusicSubMode(musicSubMode - 1);
				}
				else
				{
					SelectVideo(currentIndex - 1);
				}
				break;
			case GamePadButton.RightShoulder:
				if (musicMode)
				{
					SetMusicSubMode(musicSubMode + 1);
				}
				else
				{
					SelectVideo(currentIndex + 1);
				}
				break;
			case GamePadButton.A:
				EnterPlayback();
				break;
			case GamePadButton.Y:
				CycleContentArea();
				break;
			case GamePadButton.B:
				if (musicMode && musicSubMode != 0)
				{
					// B dentro de Karaokê/Balada volta ao submodo Ouvir,
					// sem sair da área MÚSICA.
					SetMusicSubMode(0);
				}
				else if (CurrentAreaIndex == 1)
				{
					exitPrompt.IsVisible = true;
				}
				else
				{
					SetContentArea(1);
				}
				break;
			case GamePadButton.X:
			case GamePadButton.Start:
			case GamePadButton.Back:
				break;
			}
		}
		else if (playingMode && (karaokeMode || partyMode))
		{
			HandlePartyKaraokeButton(e.Button);
		}
		else if (e.Button == GamePadButton.Start)
		{
			SwitchVariantAsync();
		}
		else
		{
			if (switchingVariant)
			{
				return;
			}
			if (e.Button == GamePadButton.Y)
			{
				if (playerHud.IsVisible)
				{
					playerHud.IsVisible = false;
				}
				else
				{
					ShowHud();
				}
				return;
			}
			bool isVisible = playerHud.IsVisible;
			if (e.Button == GamePadButton.A && !isVisible)
			{
				ShowHud();
				return;
			}
			ShowHud();
			if (e.Button == GamePadButton.B)
			{
				ReturnHome();
				return;
			}
			if (player == null || loading)
			{
				switch (e.Button)
				{
				case GamePadButton.A:
					if (loading)
					{
						playWhenReady = !playWhenReady;
						playbackState.Text = (playWhenReady ? "VAI REPRODUZIR QUANDO PRONTO" : "VAI PAUSAR QUANDO PRONTO");
					}
					else
					{
						playWhenReady = true;
						OpenVideo(currentIndex, autoPlay: true);
					}
					break;
				case GamePadButton.X:
					ToggleMute();
					break;
				case GamePadButton.DPadUp:
					OpenVideo(currentIndex - 1, autoPlay: true);
					break;
				case GamePadButton.DPadDown:
					OpenVideo(currentIndex + 1, autoPlay: true);
					break;
				case GamePadButton.B:
				case GamePadButton.Y:
					break;
				}
				return;
			}
			switch (e.Button)
			{
			case GamePadButton.A:
				if (playbackFailed)
				{
					playbackFailed = false;
					playWhenReady = true;
					OpenVideo(currentIndex, autoPlay: true);
					break;
				}
				if (player.State == MediaState.Playing)
				{
					player.Pause();
					playbackState.Text = "PAUSADO  ·  A PARA RETOMAR";
					hudHideAt = double.PositiveInfinity;
					break;
				}
				if (player.State == MediaState.Ended)
				{
					player.Seek(TimeSpan.Zero);
				}
				player.Play();
				playbackState.Text = "REPRODUZINDO";
				hudHideAt = XboxApp.Now + 4200.0;
				break;
			case GamePadButton.B:
				ReturnHome();
				break;
			case GamePadButton.X:
				ToggleMute();
				break;
			case GamePadButton.DPadLeft:
				Seek(-10.0);
				break;
			case GamePadButton.DPadRight:
				Seek(10.0);
				break;
			case GamePadButton.LeftShoulder:
				Seek(-30.0);
				break;
			case GamePadButton.RightShoulder:
				Seek(30.0);
				break;
			case GamePadButton.DPadUp:
				OpenVideo(currentIndex - 1, autoPlay: true);
				break;
			case GamePadButton.DPadDown:
				OpenVideo(currentIndex + 1, autoPlay: true);
				break;
			case GamePadButton.Y:
			case GamePadButton.Start:
			case GamePadButton.Back:
				break;
			}
		}
	}

	private void OnTriggerMoved(object sender, GamePadTriggerMovedEventArgs e)
	{
		if (playingMode && (playerHud.IsVisible || karaokeOverlay.IsVisible || partyOverlay.IsVisible) && !updatePrompt.IsVisible && !(e.Position < 0.3))
		{
			DateTime utcNow = DateTime.UtcNow;
			if (!((utcNow - lastVolumeAdjustment).TotalMilliseconds < 180.0))
			{
				lastVolumeAdjustment = utcNow;
				ChangeVolume(volume + ((e.Side == GamePadSide.Right) ? 0.05 : (-0.05)));
				ShowHud();
			}
		}
	}

	private void ChangeVolume(double value)
	{
		volume = Math.Clamp(value, 0.0, 1.0);
		muted = false;
		if (player != null)
		{
			player.Volume = volume;
		}
		UpdateVolumeDisplay();
	}

	private void ToggleMute()
	{
		muted = !muted;
		if (player != null)
		{
			player.Volume = (muted ? 0.0 : volume);
		}
		UpdateVolumeDisplay();
		playbackState.Text = (muted ? "ÁUDIO MUDO  ·  X PARA RESTAURAR" : "ÁUDIO RESTAURADO");
	}

	private void UpdateVolumeDisplay()
	{
		playbackVolume.Text = (muted ? "MUDO" : $"VOLUME {(int)Math.Round(volume * 100.0)}%");
		volumeProgress.Value = volume * 100.0;
	}

	private static string FormatUpdateCheckError(Exception error)
	{
		List<string> list = new List<string>();
		Exception ex = error;
		while (ex != null && list.Count < 3)
		{
			string text = ex.Message.Replace('\r', ' ').Replace('\n', ' ');
			if (text.Length > 150)
			{
				text = text.Substring(0, 150) + "...";
			}
			list.Add(ex.GetType().Name + ": " + text);
			ex = ex.InnerException;
		}
		return string.Join("\n", list);
	}

	private async Task CheckForUpdatesAsync(bool manualRetry = false)
	{
		try
		{
			Reel360Update release = await UpdateService.CheckAsync();
			if (release == null)
			{
				if (manualRetry)
				{
					Avalonia.Threading.Dispatcher.UIThread.Post(delegate
					{
						updateBusy = false;
						updateCheckFailed = false;
						updatePrompt.IsVisible = false;
					});
				}
				return;
			}
			Avalonia.Threading.Dispatcher.UIThread.Post(delegate
			{
				updateBusy = false;
				updateCheckFailed = false;
				pendingUpdate = release;
				updateHeadline.Text = "VERSÃO " + release.Version + " DISPONÍVEL";
				updateMessage.Text = (string.IsNullOrWhiteSpace(release.Notes) ? "Uma atualização do Reel360 está pronta para instalar." : release.Notes);
				updateAction.Text = "A  BAIXAR E INSTALAR     ·     B  AGORA NÃO";
				updateProgress.IsVisible = false;
				updateProgressLabel.IsVisible = false;
				updateProgress.IsIndeterminate = false;
				updatePrompt.IsVisible = true;
			});
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception error = ex2;
			Avalonia.Threading.Dispatcher.UIThread.Post(delegate
			{
				updateBusy = false;
				updateCheckFailed = true;
				updateHeadline.Text = "NÃO FOI POSSÍVEL VERIFICAR";
				updateMessage.Text = "Confira a data/hora e a conexão do Xbox. Detalhe técnico:\n" + FormatUpdateCheckError(error);
				updateAction.Text = "A  TENTAR NOVAMENTE     ·     B  FECHAR";
				updateProgress.IsVisible = false;
				updateProgressLabel.IsVisible = false;
				updateProgress.IsIndeterminate = false;
				updatePrompt.IsVisible = true;
			});
			Console.WriteLine("Reel360: update check failed: " + error);
		}
	}

	private static string FormatUpdateSize(long bytes)
	{
		double num = Math.Max(0L, bytes);
		if (num >= 1048576.0)
		{
			return $"{num / 1048576.0:0.0} MB";
		}
		return $"{num / 1024.0:0} KB";
	}

	private void ShowUpdateProgress(UpdateProgress item)
	{
		updateHeadline.Text = item.Stage.ToUpperInvariant();
		if (!string.IsNullOrWhiteSpace(item.Detail))
		{
			updateMessage.Text = item.Detail;
		}
		if (item.Stage == "Verificando integridade")
		{
			updateProgress.IsIndeterminate = true;
			updateProgressLabel.Text = "Conferindo SHA-256 do pacote...";
			return;
		}
		if (item.Total <= 0)
		{
			updateProgress.IsIndeterminate = true;
			updateProgressLabel.Text = ((item.Stage == "Baixando pacote") ? (FormatUpdateSize(item.Current) + " recebidos") : (item.Stage.ToUpperInvariant() + "..."));
			return;
		}
		updateProgress.IsIndeterminate = false;
		double value = Math.Clamp((double)item.Current * 100.0 / (double)item.Total, 0.0, 100.0);
		updateProgress.Value = value;
		switch (item.Stage)
		{
		case "Baixando pacote":
			updateProgressLabel.Text = $"{value:0}%  ·  {FormatUpdateSize(item.Current)} / {FormatUpdateSize(item.Total)}";
			break;
		case "Download concluído":
			updateProgressLabel.Text = "100%  ·  " + FormatUpdateSize(item.Current) + " recebidos";
			break;
		case "Integridade validada":
			updateProgressLabel.Text = "100%  ·  SHA-256 confirmado";
			break;
		case "Preparando arquivos":
		case "Aplicando arquivos":
			updateProgressLabel.Text = $"{item.Current:0} de {item.Total:0} arquivos  ·  {value:0}%";
			break;
		default:
			updateProgressLabel.Text = $"{value:0}%";
			break;
		}
	}

	private async Task InstallPendingUpdateAsync()
	{
		if (pendingUpdate == null)
		{
			return;
		}
		updateBusy = true;
		updateHeadline.Text = "ATUALIZANDO REEL360";
		updateMessage.Text = "Baixando e verificando o pacote. Mantenha o console ligado.";
		updateAction.Text = "NÃO DESLIGUE O CONSOLE";
		updateProgressLabel.Text = "Conectando ao servidor de atualização...";
		updateProgressLabel.IsVisible = true;
		updateProgress.IsVisible = true;
		updateProgress.IsIndeterminate = true;
		updateProgress.Value = 0.0;
		Progress<UpdateProgress> progress = new Progress<UpdateProgress>(delegate(UpdateProgress item)
		{
			Avalonia.Threading.Dispatcher.UIThread.Post(delegate
			{
				ShowUpdateProgress(item);
			});
		});
		try
		{
			int value = await UpdateService.DownloadAndInstallAsync(pendingUpdate, progress);
			updateProgress.IsIndeterminate = false;
			updateProgress.Value = 100.0;
			updateProgressLabel.Text = "100%  ·  Atualização instalada";
			updateHeadline.Text = "ATUALIZAÇÃO INSTALADA";
			updateMessage.Text = $"Reel360 {pendingUpdate.Version} foi aplicado ({value} arquivos). A tenta reabrir o Reel360; se o console voltar ao Aurora, inicie o app por lá. B sai sem reabrir.";
			updateAction.Text = "A  REABRIR REEL360     ·     B  NÃO REABRIR";
			updateInstalled = true;
		}
		catch (Exception ex)
		{
			updateProgress.IsVisible = false;
			updateProgressLabel.IsVisible = false;
			updateProgress.IsIndeterminate = false;
			updateHeadline.Text = "NÃO FOI POSSÍVEL ATUALIZAR";
			updateMessage.Text = ex.GetBaseException().Message;
			updateAction.Text = "A  TENTAR DE NOVO     ·     B  FECHAR";
			Console.WriteLine("Reel360: update install failed: " + ex);
		}
		finally
		{
			updateBusy = false;
		}
	}

	private void CycleContentArea()
	{
		SetContentArea((CurrentAreaIndex + 1) % 4);
	}

	private void SetContentArea(int areaIndex)
	{
		if (playingMode || switchingVariant)
		{
			return;
		}
		areaIndex = (areaIndex + 4) % 4;
		if (areaIndex != CurrentAreaIndex)
		{
			switch (CurrentAreaIndex)
			{
			case 0:
				reelsIndex = currentIndex;
				break;
			case 1:
				libraryIndex = currentIndex;
				break;
			case 2:
				streamingIndex = currentIndex;
				break;
			case 3:
				// MÚSICA: guarda a posição do submodo que estava ativo.
				if (karaokeMode)
				{
					karaokeIndex = currentIndex;
				}
				else if (partyMode)
				{
					partyIndex = currentIndex;
				}
				else
				{
					musicIndex = currentIndex;
				}
				break;
			}
			reelsMode = areaIndex == 0;
			streamingMode = areaIndex == 2;
			musicMode = areaIndex == 3;
			// Karaokê/Balada só existem dentro de MÚSICA, no submodo lembrado.
			karaokeMode = musicMode && musicSubMode == 1;
			partyMode = musicMode && musicSubMode == 2;
			if (partyMode)
			{
				// Cada entrada na Balada reembaralha a pista.
				ShufflePartyPlaylist();
				partyIndex = 0;
			}
			videos.Clear();
			List<VideoItem> list = videos;
			list.AddRange(areaIndex switch
			{
				0 => reelsVideos,
				1 => libraryVideos,
				2 => streamingVideos,
				_ => MusicSubModeVideos,
			});
			int value = areaIndex switch
			{
				0 => reelsIndex,
				1 => libraryIndex,
				2 => streamingIndex,
				_ => MusicSubModeIndex,
			};
			currentIndex = ((videos.Count != 0) ? Math.Clamp(value, 0, videos.Count - 1) : 0);
			HideFilmDetails();
			if (filmSearchOverlay.IsVisible)
			{
				HideFilmSearch();
			}
			homeOverlay.IsVisible = !streamingMode;
			filmOverlay.IsVisible = streamingMode;
			if (streamingMode)
			{
				RebuildFilmRows();
				VideoItem focused = FocusedFilm;
				if (focused != null)
				{
					currentIndex = Math.Max(0, videos.IndexOf(focused));
				}
			}
			libraryScroller.Content = BuildLibraryRows();
			playWhenReady = false;
			if (player != null)
			{
				player.Ended -= OnVideoEnded;
				player.Failed -= OnVideoFailed;
				player.Dispose();
				player = null;
				video.Player = null;
			}
			UpdateHomeDetails();
			if (streamingMode)
			{
				UpdateFilmBrowser();
			}
			if (videos.Count == 0)
			{
				playbackState.Text = ((streamingMode && streamingCatalogBusy) ? "CARREGANDO CATÁLOGO" : (streamingMode ? "SEM FILMES DISPONÍVEIS" : (karaokeMode ? "SEM MÚSICAS NO PALCO" : (partyMode ? "SEM FAIXAS NA PISTA" : (musicMode ? "SEM FAIXAS MP3" : (reelsMode ? "SEM CLIPES REELS" : "BIBLIOTECA VAZIA"))))));
			}
			OpenVideo(currentIndex, autoPlay: false);
		}
	}

	// Lista e posição do submodo ativo de MÚSICA (Ouvir/Karaokê/Balada).
	private List<VideoItem> MusicSubModeVideos => musicSubMode switch
	{
		1 => karaokeVideos,
		2 => partyVideos,
		_ => musicVideos,
	};

	private int MusicSubModeIndex => musicSubMode switch
	{
		1 => karaokeIndex,
		2 => partyIndex,
		_ => musicIndex,
	};

	/// <summary>
	/// Troca o submodo dentro da área MÚSICA (0 Ouvir · 1 Karaokê · 2 Balada),
	/// sem sair da área. LB/RB na tela inicial de MÚSICA chama isto; o B em
	/// Karaokê/Balada volta para Ouvir. A posição de cada submodo é lembrada
	/// e entrar na Balada reembaralha a playlist, como antes.
	/// </summary>
	private void SetMusicSubMode(int subMode)
	{
		if (playingMode || switchingVariant || !musicMode)
		{
			return;
		}
		subMode = (subMode + 3) % 3;
		if (subMode == musicSubMode)
		{
			return;
		}
		if (karaokeMode)
		{
			karaokeIndex = currentIndex;
		}
		else if (partyMode)
		{
			partyIndex = currentIndex;
		}
		else
		{
			musicIndex = currentIndex;
		}
		musicSubMode = subMode;
		karaokeMode = musicSubMode == 1;
		partyMode = musicSubMode == 2;
		if (partyMode)
		{
			ShufflePartyPlaylist();
			partyIndex = 0;
		}
		videos.Clear();
		videos.AddRange(MusicSubModeVideos);
		currentIndex = videos.Count != 0 ? Math.Clamp(MusicSubModeIndex, 0, videos.Count - 1) : 0;
		libraryScroller.Content = BuildLibraryRows();
		playWhenReady = false;
		if (player != null)
		{
			player.Ended -= OnVideoEnded;
			player.Failed -= OnVideoFailed;
			player.Dispose();
			player = null;
			video.Player = null;
		}
		UpdateHomeDetails();
		if (videos.Count == 0)
		{
			playbackState.Text = karaokeMode ? "SEM MÚSICAS NO PALCO" : (partyMode ? "SEM FAIXAS NA PISTA" : "SEM FAIXAS MP3");
		}
		OpenVideo(currentIndex, autoPlay: false);
	}

	private void SelectVideo(int index)
	{
		if (videos.Count != 0)
		{
			int num = (index + videos.Count) % videos.Count;
			if (num != currentIndex)
			{
				OpenVideo(num, autoPlay: false);
			}
		}
	}

	private void EnterPlayback()
	{
		if (videos.Count == 0)
		{
			return;
		}
		playingMode = true;
		homeShade.IsVisible = false;
		homeOverlay.IsVisible = false;
		filmOverlay.IsVisible = false;
		karaokeOverlay.IsVisible = karaokeMode;
		partyOverlay.IsVisible = partyMode;
		if (karaokeMode)
		{
			LoadKaraokeForCurrent();
		}
		if (partyMode)
		{
			UpdatePartyTrackInfo();
		}
		HideFilmDetails();
		if (filmSearchOverlay.IsVisible)
		{
			HideFilmSearch();
		}
		playerHud.IsVisible = true;
		if (loading || player == null)
		{
			playWhenReady = true;
			if (!loading)
			{
				OpenVideo(currentIndex, autoPlay: true);
			}
			ShowHud();
			return;
		}
		if (player.State == MediaState.Ended)
		{
			player.Seek(TimeSpan.Zero);
		}
		player.Play();
		playbackState.Text = "REPRODUZINDO";
		ShowHud();
	}

	private void ReturnHome()
	{
		MediaPlayer mediaPlayer = player;
		if (mediaPlayer != null && mediaPlayer.State == MediaState.Playing)
		{
			player.Pause();
		}
		playWhenReady = false;
		playingMode = false;
		playerHud.IsVisible = false;
		homeShade.IsVisible = true;
		homeOverlay.IsVisible = !streamingMode;
		filmOverlay.IsVisible = streamingMode;
		karaokeOverlay.IsVisible = false;
		partyOverlay.IsVisible = false;
		UpdateHomeDetails();
		if (streamingMode)
		{
			UpdateFilmBrowser();
		}
	}

	private void ShowHud()
	{
		if (karaokeMode || partyMode)
		{
			playerHud.IsVisible = false;
			return;
		}
		playerHud.IsVisible = true;
		MediaPlayer mediaPlayer = player;
		hudHideAt = ((mediaPlayer != null && mediaPlayer.State == MediaState.Paused) ? double.PositiveInfinity : (XboxApp.Now + 4200.0));
	}

	private void Seek(double seconds)
	{
		if (player == null)
		{
			return;
		}
		TimeSpan timeSpan = player.Position + TimeSpan.FromSeconds(seconds);
		if (timeSpan < TimeSpan.Zero)
		{
			timeSpan = TimeSpan.Zero;
		}
		TimeSpan? duration = player.Duration;
		if (duration.HasValue)
		{
			TimeSpan valueOrDefault = duration.GetValueOrDefault();
			if (timeSpan > valueOrDefault)
			{
				timeSpan = valueOrDefault;
			}
		}
		player.Seek(timeSpan);
	}

	private void UpdateStatus()
	{
		UpdatePartyKaraokeFrame();
		if (player == null)
		{
			return;
		}
		try
		{
			TimeSpan position = player.Position;
			TimeSpan? duration = player.Duration;
			playbackPosition.Text = FormatTime(position);
			if (duration.HasValue)
			{
				TimeSpan valueOrDefault = duration.GetValueOrDefault();
				if (valueOrDefault.TotalMilliseconds > 0.0)
				{
					playbackProgress.Value = Math.Clamp(position.TotalMilliseconds / valueOrDefault.TotalMilliseconds * 100.0, 0.0, 100.0);
				}
			}
			if (player.State == MediaState.Playing)
			{
				playbackState.Text = "REPRODUZINDO";
				if (playingMode && XboxApp.Now >= hudHideAt)
				{
					playerHud.IsVisible = false;
				}
			}
			else if (player.State == MediaState.Paused && playingMode)
			{
				playbackState.Text = "PAUSADO  ·  A PARA RETOMAR";
				playerHud.IsVisible = true;
			}
		}
		catch (ObjectDisposedException)
		{
		}
	}
}
