using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Adk360.Input;
using Adk360.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Reel360;

/// <summary>
/// Submodos Karaokê e Balada (0.4.0) dentro da área MÚSICA.
/// O ciclo do botão Y é REELS → TRAILERS → FILMES → MÚSICA; dentro de
/// MÚSICA, LB/RB troca entre Ouvir, Karaokê e Balada (ver MainView).
///
/// Karaokê: toca MP3/vídeos locais do usuário (Library/Karaoke/ e MP3 da
/// Library com letra) e mostra a letra sincronizada de um arquivo .lrc com o
/// mesmo nome da faixa (ver LyricsService). Sem .lrc, mostra como adicionar.
/// Nenhuma letra ou música é baixada de fora.
///
/// Balada: playlist contínua e aleatória dos MP3 locais, em tela cheia com
/// visual animado. A camada Adk360 não expõe FFT nem nível de áudio
/// (MediaPlayer só oferece posição/duração/volume), então a animação é
/// temporizada — pulso estimado de ~122 BPM com barras pseudo-aleatórias —
/// e não reage ao áudio de verdade. Isso está documentado na tela do modo.
/// </summary>
public sealed partial class MainView
{
	private static readonly string KaraokePath = Path.Combine(LibraryPath, "Karaoke");

	private static readonly Color KaraokeAccent = Color.FromRgb(255, 92, 168);

	private static readonly Color PartyAccent = Color.FromRgb(255, 176, 66);

	private readonly List<VideoItem> karaokeVideos;

	private readonly List<VideoItem> partyVideos = new List<VideoItem>();

	private int karaokeIndex;

	private int partyIndex;

	private bool karaokeMode;

	private bool partyMode;

	private readonly Grid karaokeOverlay;

	private readonly Grid partyOverlay;

	// ---- Karaokê ----
	private readonly TextBlock karaokeTitle = Text("", 26.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock karaokePrevLine = CenteredText("", 20.0, Color.FromRgb(140, 152, 175));

	private readonly TextBlock karaokeCurrentLine = CenteredText("", 40.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock karaokeNextLine = CenteredText("", 24.0, Color.FromRgb(205, 214, 230), FontWeight.Bold);

	private readonly Border karaokeEmptyHint = new Border();

	private readonly ProgressBar karaokeProgress = new ProgressBar
	{
		Minimum = 0.0,
		Maximum = 100.0,
		Height = 6.0,
		Background = new SolidColorBrush(Color.FromRgb(75, 79, 89)),
		Foreground = new SolidColorBrush(KaraokeAccent)
	};

	private readonly TextBlock karaokeTime = Text("00:00 / --:--", 13.0, Color.FromRgb(215, 221, 232), FontWeight.Bold);

	private List<LyricLine> karaokeLyrics = new List<LyricLine>();

	private int karaokeLyricIndex = -2;

	private string karaokeLyricsForPath = "";

	// ---- Balada ----
	private readonly Canvas partyCanvas = new Canvas
	{
		Width = 1280.0,
		Height = 720.0
	};

	private readonly List<Border> partyBars = new List<Border>();

	private readonly Border partyOrb = new Border
	{
		Width = 190.0,
		Height = 190.0,
		CornerRadius = new CornerRadius(95.0),
		Background = new SolidColorBrush(Color.FromArgb(90, PartyAccent.R, PartyAccent.G, PartyAccent.B)),
		BorderBrush = new SolidColorBrush(Color.FromArgb(170, PartyAccent.R, PartyAccent.G, PartyAccent.B)),
		BorderThickness = new Thickness(2.0),
		Child = CenteredText("♫", 72, Colors.White, FontWeight.Bold)
	};

	private readonly TextBlock partyTitle = CenteredText("", 38.0, Colors.White, FontWeight.Bold);

	private readonly TextBlock partyNext = CenteredText("", 16.0, Color.FromRgb(215, 221, 232), FontWeight.Bold);

	private readonly TextBlock partyState = CenteredText("", 14.0, PartyAccent, FontWeight.Bold);

	private readonly ProgressBar partyProgress = new ProgressBar
	{
		Minimum = 0.0,
		Maximum = 100.0,
		Height = 5.0,
		Background = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
		Foreground = new SolidColorBrush(PartyAccent)
	};

	private static readonly Color[] PartyPalette =
	{
		Color.FromRgb(255, 176, 66),
		Color.FromRgb(255, 92, 168),
		Color.FromRgb(102, 229, 239),
		Color.FromRgb(174, 129, 255),
		Color.FromRgb(120, 255, 170),
		Color.FromRgb(255, 84, 112)
	};

	private const double PartyBeatsPerMinute = 122.0;

	private double partyPhaseSeconds;

	private double partyLastTickMs = -1;

	private readonly Random partyRandom = new Random();

	// ------------------------------------------------------------- descoberta

	/// <summary>
	/// Faixas do Karaokê: tudo em Library/Karaoke/ (MP3 e vídeo) mais os MP3
	/// da Library que tenham um .lrc correspondente. A letra é o .lrc de mesmo
	/// nome ao lado da faixa (ou em Library/Karaoke/).
	/// </summary>
	private List<VideoItem> DiscoverKaraoke()
	{
		List<VideoItem> items = new List<VideoItem>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			if (!Directory.Exists(KaraokePath))
			{
				Directory.CreateDirectory(KaraokePath);
			}

			IEnumerable<string> karaokeFiles = Directory.EnumerateFiles(KaraokePath)
				.Where(path => IsKaraokeMedia(path));
			IEnumerable<string> libraryWithLyrics = Directory.Exists(LibraryPath)
				? Directory.EnumerateFiles(LibraryPath)
					.Where(path => Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase)
						&& LyricsService.HasLyrics(path, KaraokePath))
				: Enumerable.Empty<string>();

			foreach (string path in karaokeFiles.Concat(libraryWithLyrics)
				.OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
			{
				string fullPath = Path.GetFullPath(path);
				if (!seen.Add(fullPath))
				{
					continue;
				}
				(string title, VideoVariant variant) = DescribeVideoFile(path);
				bool hasLyrics = LyricsService.HasLyrics(path, KaraokePath);
				items.Add(new VideoItem(
					title,
					new List<VideoVariant> { variant },
					isStreaming: false,
					metadata: hasLyrics ? "MÚSICA  ·  KARAOKÊ  ·  COM LETRA .LRC" : "MÚSICA  ·  KARAOKÊ  ·  SEM LETRA",
					description: hasLyrics
						? "Letra sincronizada encontrada (.lrc). Aperte A e cante junto."
						: "Sem letra ainda. Coloque um arquivo .lrc com o mesmo nome da faixa em Reel360/Library/Karaoke/ para cantar com a letra na tela.",
					posterPath: FindLocalPoster(path)));
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("Reel360: karaoke scan failed: " + ex.Message);
		}
		return items.OrderBy(item => item.Title, StringComparer.OrdinalIgnoreCase).ToList();
	}

	private static bool IsKaraokeMedia(string path)
	{
		string extension = Path.GetExtension(path);
		return AudioExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
			|| VideoExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>
	/// (Re)embaralha a playlist da Balada a partir dos MP3 locais.
	/// Sem repetir faixa até a lista acabar; ao reembaralhar no fim,
	/// evita começar com a mesma faixa que acabou de tocar.
	/// </summary>
	private void ShufflePartyPlaylist(string avoidFirstTitle = null)
	{
		partyVideos.Clear();
		partyVideos.AddRange(musicVideos);
		for (int i = partyVideos.Count - 1; i > 0; i--)
		{
			int j = partyRandom.Next(i + 1);
			(partyVideos[i], partyVideos[j]) = (partyVideos[j], partyVideos[i]);
		}
		if (avoidFirstTitle != null && partyVideos.Count > 1
			&& string.Equals(partyVideos[0].Title, avoidFirstTitle, StringComparison.OrdinalIgnoreCase))
		{
			(partyVideos[0], partyVideos[1]) = (partyVideos[1], partyVideos[0]);
		}
	}

	// ------------------------------------------------------------------ build

	private Grid BuildKaraokeOverlay()
	{
		Grid root = new Grid
		{
			Background = new SolidColorBrush(Color.FromArgb(215, 10, 6, 18)),
			IsVisible = false
		};
		Grid layout = new Grid
		{
			Margin = new Thickness(64.0, 36.0, 64.0, 30.0),
			RowDefinitions = new RowDefinitions("Auto,*,Auto")
		};

		StackPanel header = new StackPanel
		{
			Spacing = 4.0
		};
		header.Children.Add(Text("REEL360  ·  MÚSICA  ·  KARAOKÊ", 12.0, KaraokeAccent, FontWeight.Bold));
		header.Children.Add(karaokeTitle);
		layout.Children.Add(header);
		Grid.SetRow(header, 0);

		StackPanel lyrics = new StackPanel
		{
			Spacing = 18.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		karaokePrevLine.Opacity = 0.75;
		karaokeCurrentLine.Foreground = new SolidColorBrush(KaraokeAccent);
		lyrics.Children.Add(karaokePrevLine);
		lyrics.Children.Add(karaokeCurrentLine);
		lyrics.Children.Add(karaokeNextLine);

		karaokeEmptyHint.Background = new SolidColorBrush(Color.FromArgb(38, KaraokeAccent.R, KaraokeAccent.G, KaraokeAccent.B));
		karaokeEmptyHint.BorderBrush = new SolidColorBrush(Color.FromArgb(110, KaraokeAccent.R, KaraokeAccent.G, KaraokeAccent.B));
		karaokeEmptyHint.BorderThickness = new Thickness(1.0);
		karaokeEmptyHint.CornerRadius = new CornerRadius(18.0);
		karaokeEmptyHint.Padding = new Thickness(22.0, 16.0);
		karaokeEmptyHint.MaxWidth = 820.0;
		karaokeEmptyHint.HorizontalAlignment = HorizontalAlignment.Center;
		karaokeEmptyHint.Child = CenteredText(
			"Esta faixa ainda não tem letra sincronizada.\n" +
			"Coloque um arquivo .lrc com o mesmo nome da música em Reel360/Library/Karaoke/\n" +
			"(ex.: minha-musica.mp3 + minha-musica.lrc) e ela aparece aqui, linha a linha.\n" +
			"A música toca normalmente enquanto isso. ♫",
			16.0, Color.FromRgb(232, 236, 245));
		karaokeEmptyHint.IsVisible = false;
		lyrics.Children.Add(karaokeEmptyHint);
		layout.Children.Add(lyrics);
		Grid.SetRow(lyrics, 1);

		StackPanel footer = new StackPanel
		{
			Spacing = 8.0
		};
		Grid timeRow = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto")
		};
		timeRow.Children.Add(Text("A  PAUSAR/RETOMAR   ·   ← →  ±10s   ·   LB/RB  FAIXA   ·   X  MUDO   ·   B  VOLTAR",
			12.0, Color.FromRgb(190, 198, 214), FontWeight.Bold));
		timeRow.Children.Add(karaokeTime);
		Grid.SetColumn(karaokeTime, 1);
		footer.Children.Add(karaokeProgress);
		footer.Children.Add(timeRow);
		layout.Children.Add(footer);
		Grid.SetRow(footer, 2);

		root.Children.Add(layout);
		return root;
	}

	private Grid BuildPartyOverlay()
	{
		Grid root = new Grid
		{
			Background = new SolidColorBrush(Color.FromRgb(10, 8, 24)),
			IsVisible = false
		};

		// Barras do visual animado (temporizado; ver nota da classe).
		const int barCount = 28;
		const double barWidth = 30.0;
		const double barSpacing = 12.0;
		double totalWidth = (barCount * barWidth) + ((barCount - 1) * barSpacing);
		double startX = (1280.0 - totalWidth) / 2.0;
		for (int i = 0; i < barCount; i++)
		{
			Color color = PartyPalette[i % PartyPalette.Length];
			Border bar = new Border
			{
				Width = barWidth,
				Height = 60.0,
				CornerRadius = new CornerRadius(8.0, 8.0, 0.0, 0.0),
				Background = new SolidColorBrush(Color.FromArgb(190, color.R, color.G, color.B))
			};
			Canvas.SetLeft(bar, startX + (i * (barWidth + barSpacing)));
			Canvas.SetTop(bar, 720.0 - 60.0);
			partyBars.Add(bar);
			partyCanvas.Children.Add(bar);
		}
		Canvas.SetLeft(partyOrb, (1280.0 - 190.0) / 2.0);
		Canvas.SetTop(partyOrb, 120.0);
		partyCanvas.Children.Add(partyOrb);
		root.Children.Add(partyCanvas);

		Grid layout = new Grid
		{
			Margin = new Thickness(64.0, 34.0, 64.0, 28.0),
			RowDefinitions = new RowDefinitions("Auto,*,Auto")
		};
		StackPanel header = new StackPanel
		{
			Spacing = 4.0,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		header.Children.Add(CenteredText("REEL360  ·  MÚSICA  ·  BALADA", 12.0, PartyAccent, FontWeight.Bold));
		header.Children.Add(partyTitle);
		header.Children.Add(partyNext);
		header.Children.Add(partyState);
		layout.Children.Add(header);
		Grid.SetRow(header, 0);

		StackPanel footer = new StackPanel
		{
			Spacing = 8.0
		};
		footer.Children.Add(partyProgress);
		footer.Children.Add(CenteredText(
			"A  PAUSAR/RETOMAR   ·   LB/RB  FAIXA   ·   ← →  ±10s   ·   X  MUDO   ·   LT/RT  VOLUME   ·   B  VOLTAR",
			12.0, Color.FromRgb(205, 212, 226), FontWeight.Bold));
		layout.Children.Add(footer);
		Grid.SetRow(footer, 2);
		root.Children.Add(layout);
		return root;
	}

	// -------------------------------------------------------------- reprodução

	/// <summary>Carrega a letra da faixa atual do Karaokê (se houver .lrc).</summary>
	private void LoadKaraokeForCurrent()
	{
		if (videos.Count == 0 || currentIndex < 0 || currentIndex >= videos.Count)
		{
			karaokeLyrics = new List<LyricLine>();
			karaokeLyricsForPath = "";
			karaokeLyricIndex = -2;
			return;
		}
		VideoItem item = videos[currentIndex];
		string path = item.SelectedVariant.Path;
		karaokeTitle.Text = item.Title;
		if (!string.Equals(path, karaokeLyricsForPath, StringComparison.OrdinalIgnoreCase))
		{
			karaokeLyricsForPath = path;
			string lyricsPath = LyricsService.FindLyricsPath(path, KaraokePath);
			karaokeLyrics = lyricsPath != null ? LyricsService.Load(lyricsPath) : new List<LyricLine>();
			karaokeLyricIndex = -2;
		}
		karaokeEmptyHint.IsVisible = karaokeLyrics.Count == 0;
		UpdateKaraokeLyrics(force: true);
	}

	private void UpdateKaraokeLyrics(bool force = false)
	{
		if (karaokeLyrics.Count == 0)
		{
			karaokePrevLine.Text = "";
			karaokeCurrentLine.Text = "";
			karaokeNextLine.Text = "";
			return;
		}
		TimeSpan position = player?.Position ?? TimeSpan.Zero;
		int index = LyricsService.IndexAt(karaokeLyrics, position);
		if (!force && index == karaokeLyricIndex)
		{
			return;
		}
		karaokeLyricIndex = index;
		karaokePrevLine.Text = index > 0 ? karaokeLyrics[index - 1].Text : "";
		karaokeCurrentLine.Text = index >= 0 ? karaokeLyrics[index].Text : "♪  ♪  ♪";
		karaokeNextLine.Text = index + 1 < karaokeLyrics.Count ? karaokeLyrics[index + 1].Text : "";
	}

	private void UpdatePartyTrackInfo()
	{
		if (videos.Count == 0 || currentIndex < 0 || currentIndex >= videos.Count)
		{
			partyTitle.Text = "Balada sem músicas";
			partyNext.Text = "Adicione MP3 à pasta Reel360/Library/.";
			return;
		}
		partyTitle.Text = videos[currentIndex].Title;
		partyNext.Text = videos.Count > 1
			? "A SEGUIR: " + videos[(currentIndex + 1) % videos.Count].Title.ToUpperInvariant()
			: "PLAYLIST ALEATÓRIA  ·  1 FAIXA";
	}

	/// <summary>
	/// Chamado a cada frame (XboxApp.Frame via UpdateStatus) enquanto o
	/// Karaokê ou a Balada estão em reprodução.
	/// </summary>
	private void UpdatePartyKaraokeFrame()
	{
		if (!playingMode || player == null)
		{
			partyLastTickMs = -1;
			return;
		}

		if (karaokeMode && karaokeOverlay.IsVisible)
		{
			UpdateKaraokeLyrics();
			UpdatePartyKaraokeProgress(karaokeProgress, karaokeTime);
		}
		else if (partyMode && partyOverlay.IsVisible)
		{
			AnimateParty();
			UpdatePartyKaraokeProgress(partyProgress, null);
			partyState.Text = player.State == MediaState.Playing
				? $"TOCANDO  ·  VOLUME {(int)Math.Round((muted ? 0.0 : volume) * 100.0)}%"
				: "PAUSADO  ·  A PARA RETOMAR";
		}
	}

	private void UpdatePartyKaraokeProgress(ProgressBar bar, TextBlock timeLabel)
	{
		TimeSpan position = player.Position;
		TimeSpan? duration = player.Duration;
		if (duration.HasValue && duration.Value.TotalMilliseconds > 0)
		{
			bar.Value = Math.Clamp(position.TotalMilliseconds / duration.Value.TotalMilliseconds * 100.0, 0.0, 100.0);
			if (timeLabel != null)
			{
				timeLabel.Text = FormatTime(position) + " / " + FormatTime(duration.Value);
			}
		}
		else
		{
			bar.Value = 0.0;
			if (timeLabel != null)
			{
				timeLabel.Text = FormatTime(position) + " / --:--";
			}
		}
	}

	/// <summary>
	/// Animação temporizada da Balada. Sem acesso a FFT/nível de áudio na
	/// camada Adk360, o pulso segue um andamento estimado (~122 BPM) e as
	/// barras combinam senoides com fases próprias — visual de festa,
	/// não um analisador de espectro de verdade.
	/// </summary>
	private void AnimateParty()
	{
		double nowMs = XboxApp.Now;
		if (partyLastTickMs >= 0 && player.State == MediaState.Playing)
		{
			partyPhaseSeconds += Math.Min(0.1, (nowMs - partyLastTickMs) / 1000.0);
		}
		partyLastTickMs = nowMs;

		double beat = partyPhaseSeconds * PartyBeatsPerMinute / 60.0;
		double pulse = Math.Pow(1.0 - (beat - Math.Floor(beat)), 2.0); // 1 na batida, decai

		for (int i = 0; i < partyBars.Count; i++)
		{
			double wave = 0.5
				+ (0.28 * Math.Sin((partyPhaseSeconds * 2.1) + (i * 0.55)))
				+ (0.22 * Math.Sin((partyPhaseSeconds * 3.7) - (i * 0.31)));
			double height = 36.0 + (wave * 150.0) + (pulse * 90.0 * (0.4 + (0.6 * Math.Abs(Math.Sin(i * 1.7)))));
			height = Math.Clamp(height, 24.0, 300.0);
			Border bar = partyBars[i];
			bar.Height = height;
			Canvas.SetTop(bar, 720.0 - height);
			Color color = PartyPalette[(i + (int)Math.Floor(beat / 4.0)) % PartyPalette.Length];
			bar.Background = new SolidColorBrush(Color.FromArgb(
				(byte)(150 + (pulse * 90.0)), color.R, color.G, color.B));
		}

		double scale = 1.0 + (pulse * 0.16);
		partyOrb.RenderTransform = new ScaleTransform(scale, scale);
		partyOrb.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
	}

	// --------------------------------------------------------------- controles

	private void HandlePartyKaraokeButton(GamePadButton button)
	{
		switch (button)
		{
			case GamePadButton.B:
				ReturnHome();
				break;
			case GamePadButton.A:
				if (player == null || loading)
				{
					playWhenReady = true;
					if (!loading)
					{
						OpenVideo(currentIndex, autoPlay: true);
					}
				}
				else if (playbackFailed)
				{
					playbackFailed = false;
					OpenVideo(currentIndex, autoPlay: true);
				}
				else if (player.State == MediaState.Playing)
				{
					player.Pause();
				}
				else
				{
					if (player.State == MediaState.Ended)
					{
						player.Seek(TimeSpan.Zero);
					}
					player.Play();
				}
				break;
			case GamePadButton.X:
				ToggleMute();
				break;
			case GamePadButton.DPadLeft:
				if (player != null && !loading)
				{
					Seek(-10.0);
				}
				break;
			case GamePadButton.DPadRight:
				if (player != null && !loading)
				{
					Seek(10.0);
				}
				break;
			case GamePadButton.DPadUp:
			case GamePadButton.LeftShoulder:
				OpenVideo(currentIndex - 1, autoPlay: true);
				break;
			case GamePadButton.DPadDown:
			case GamePadButton.RightShoulder:
				OpenVideo(currentIndex + 1, autoPlay: true);
				break;
			case GamePadButton.Start:
				if (partyMode)
				{
					// Reembaralha a playlist mantendo a faixa atual no topo.
					string currentTitle = videos.Count > 0 ? videos[currentIndex].Title : null;
					ShufflePartyPlaylist();
					videos.Clear();
					videos.AddRange(partyVideos);
					int index = videos.FindIndex(item =>
						string.Equals(item.Title, currentTitle, StringComparison.OrdinalIgnoreCase));
					if (index > 0)
					{
						(videos[0], videos[index]) = (videos[index], videos[0]);
						currentIndex = 0;
					}
					UpdatePartyTrackInfo();
				}
				break;
		}
	}

	/// <summary>
	/// Fim de faixa no Karaokê/Balada. Retorna true se tratou (não usa o
	/// comportamento padrão de OnVideoEnded).
	/// </summary>
	private bool HandlePartyKaraokeEnded()
	{
		if (partyMode)
		{
			if (videos.Count == 0)
			{
				return true;
			}
			if (currentIndex + 1 < videos.Count)
			{
				OpenVideo(currentIndex + 1, autoPlay: true);
			}
			else
			{
				// Playlist acabou: reembaralha e continua a festa.
				ShufflePartyPlaylist(avoidFirstTitle: videos[currentIndex].Title);
				videos.Clear();
				videos.AddRange(partyVideos);
				OpenVideo(0, autoPlay: true);
			}
			return true;
		}
		if (karaokeMode)
		{
			if (currentIndex + 1 < videos.Count)
			{
				OpenVideo(currentIndex + 1, autoPlay: true);
			}
			else
			{
				playbackState.Text = "FIM DO KARAOKÊ · B PARA VOLTAR";
				karaokeCurrentLine.Text = "♪  FIM  ♪";
				karaokeNextLine.Text = "B para voltar à lista do Karaokê";
			}
			return true;
		}
		return false;
	}
}
