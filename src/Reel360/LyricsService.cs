using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Reel360;

/// <summary>Uma linha de letra sincronizada (arquivo .lrc).</summary>
internal sealed record LyricLine(TimeSpan Time, string Text);

/// <summary>
/// Letras sincronizadas locais para o modo Karaokê (0.4.0).
///
/// Convenção de arquivos (documentada também na tela do app):
///   Reel360/Library/Karaoke/minha-musica.mp3
///   Reel360/Library/Karaoke/minha-musica.lrc
/// ou o .lrc ao lado do MP3 na Library:
///   Reel360/Library/minha-musica.mp3
///   Reel360/Library/minha-musica.lrc
/// (também aceita o .lrc dentro de Library/Karaoke para um MP3 da Library).
///
/// Nenhuma letra é baixada de serviço externo: só arquivos que o próprio
/// usuário colocou no console.
/// </summary>
internal static class LyricsService
{
	// [mm:ss], [mm:ss.xx] ou [mm:ss.xxx] — pode haver vários por linha.
	private static readonly Regex Timestamp = new Regex(
		@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]",
		RegexOptions.Compiled);

	private static readonly Regex OffsetTag = new Regex(
		@"\[offset:\s*([+-]?\d+)\s*\]",
		RegexOptions.Compiled | RegexOptions.IgnoreCase);

	/// <summary>
	/// Procura o .lrc correspondente a um arquivo de mídia.
	/// Retorna o caminho encontrado ou null.
	/// </summary>
	public static string FindLyricsPath(string mediaPath, string karaokeDirectory)
	{
		if (string.IsNullOrWhiteSpace(mediaPath))
		{
			return null;
		}
		string directory = Path.GetDirectoryName(mediaPath) ?? "";
		string baseName = Path.GetFileNameWithoutExtension(mediaPath);

		string beside = Path.Combine(directory, baseName + ".lrc");
		if (File.Exists(beside))
		{
			return beside;
		}
		if (!string.IsNullOrWhiteSpace(karaokeDirectory))
		{
			string inKaraoke = Path.Combine(karaokeDirectory, baseName + ".lrc");
			if (File.Exists(inKaraoke))
			{
				return inKaraoke;
			}
		}
		return null;
	}

	public static bool HasLyrics(string mediaPath, string karaokeDirectory)
	{
		return FindLyricsPath(mediaPath, karaokeDirectory) != null;
	}

	/// <summary>
	/// Lê e interpreta um .lrc. Linhas sem timestamp (metadados como
	/// [ti:...], [ar:...]) são ignoradas, exceto [offset:+/-ms], que desloca
	/// todos os tempos. Retorna lista ordenada por tempo (vazia se inválido).
	/// </summary>
	public static List<LyricLine> Load(string lyricsPath)
	{
		List<LyricLine> lines = new List<LyricLine>();
		if (string.IsNullOrWhiteSpace(lyricsPath) || !File.Exists(lyricsPath))
		{
			return lines;
		}
		try
		{
			string text = File.ReadAllText(lyricsPath);
			lines = Parse(text);
		}
		catch (Exception ex)
		{
			Console.WriteLine("Reel360: could not load lyrics " + lyricsPath + ": " + ex.Message);
		}
		return lines;
	}

	public static List<LyricLine> Parse(string text)
	{
		List<LyricLine> lines = new List<LyricLine>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return lines;
		}

		long offsetMs = 0;
		Match offsetMatch = OffsetTag.Match(text);
		if (offsetMatch.Success)
		{
			long.TryParse(offsetMatch.Groups[1].Value, NumberStyles.Integer,
				CultureInfo.InvariantCulture, out offsetMs);
		}

		foreach (string rawLine in text.Split('\n'))
		{
			string line = rawLine.TrimEnd('\r');
			MatchCollection matches = Timestamp.Matches(line);
			if (matches.Count == 0)
			{
				continue;
			}
			string lyric = Timestamp.Replace(line, "").Trim();
			foreach (Match match in matches)
			{
				int minutes = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
				int seconds = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
				int fractionMs = 0;
				if (match.Groups[3].Success)
				{
					string fraction = match.Groups[3].Value.PadRight(3, '0');
					fractionMs = int.Parse(fraction, CultureInfo.InvariantCulture);
				}
				long totalMs = ((minutes * 60L + seconds) * 1000L) + fractionMs + offsetMs;
				if (totalMs < 0)
				{
					totalMs = 0;
				}
				lines.Add(new LyricLine(TimeSpan.FromMilliseconds(totalMs), lyric));
			}
		}

		lines.Sort((a, b) => a.Time.CompareTo(b.Time));
		return lines;
	}

	/// <summary>
	/// Índice da linha vigente numa posição de reprodução
	/// (última linha com tempo &lt;= posição), ou -1 antes da primeira.
	/// </summary>
	public static int IndexAt(List<LyricLine> lines, TimeSpan position)
	{
		int low = 0;
		int high = lines.Count - 1;
		int result = -1;
		while (low <= high)
		{
			int mid = low + ((high - low) / 2);
			if (lines[mid].Time <= position)
			{
				result = mid;
				low = mid + 1;
			}
			else
			{
				high = mid - 1;
			}
		}
		return result;
	}
}
