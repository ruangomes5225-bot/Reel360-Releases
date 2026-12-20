using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading.Tasks;
using Adk360.Platform;

namespace Reel360;

internal static class StreamingService
{
	private const int MaxCatalogBytes = 1000000;

	private const int MaxPosterBytes = 524288;

	/// <summary>
	/// Catálogo remoto padrão (0.4.0): o mesmo GitHub Pages que já hospeda o
	/// manifesto OTA. Assim o catálogo de filmes cresce sem nova build do app.
	/// Pode ser sobrescrito por Streaming/catalog-url.txt (uma URL http/https,
	/// ou "off"/"desligado" para usar só os filmes embutidos).
	/// </summary>
	public const string DefaultCatalogUrl = "https://ruangomes5225-bot.github.io/Reel360-Releases/catalogo-filmes.json";

	/// <summary>
	/// Host do catálogo padrão. Entra na lista de hosts com TLS tolerado
	/// (ver ValidateTrustedCertificate) pelo mesmo motivo do manifesto OTA:
	/// a cadeia do GitHub Pages pode não validar na loja de raízes do Xbox 360.
	/// </summary>
	private const string CatalogHost = "ruangomes5225-bot.github.io";

	private static readonly HttpClient CatalogHttp = CreateCatalogClient();

	private static readonly HttpClient MediaHttp = CreateMediaClient();

	private static readonly List<StreamingMovie> BundledMovies = new List<StreamingMovie>
	{
		new StreamingMovie("the-great-train-robbery-1903", "O Grande Roubo do Trem", 1903, "Filme silencioso de Edwin S. Porter. A cópia indicada no catálogo está marcada como domínio público.", "public-domain", "https://archive.org/details/the-great-train-robbery-1903", "https://archive.org/download/the-great-train-robbery-1903/The%20Great%20Train%20Robbery%20%281903%29.mp4", "Assets/Movies/great-train-robbery.jpg", "Clássicos"),
		new StreamingMovie("safety-last-1923", "Safety Last!", 1923, "Comédia muda de Harold Lloyd. A obra está em domínio público no Brasil; o MP4 selecionado é H.264 sem faixa de áudio.", "public-domain", "https://archive.org/details/silent-safety-last", "https://archive.org/download/silent-safety-last/Safety%20Last%21.mp4", "Assets/Movies/safety-last.jpg", "Comédia"),
		new StreamingMovie("the-boat-1921", "The Boat", 1921, "Curta silencioso. O item do Internet Archive declara Usage: Public Domain (Creative Commons publicdomain); MP4 H.264 sem áudio.", "public-domain", "https://archive.org/details/TheBoat", "https://archive.org/download/TheBoat/The_Boat_512kb.mp4", "Assets/Movies/the-boat.jpg", "Comédia"),
		new StreamingMovie("the-balloonatic-1923", "The Balloonatic", 1923, "Curta silencioso. O item do Internet Archive declara Usage: Public Domain (Creative Commons publicdomain); MP4 H.264 sem áudio.", "public-domain", "https://archive.org/details/TheBalloonatic", "https://archive.org/download/TheBalloonatic/The_Balloonatic_512kb.mp4", "Assets/Movies/the-balloonatic.jpg", "Comédia"),
		new StreamingMovie("neighbors-1920", "Neighbors", 1920, "Curta de Buster Keaton. O item exato do Internet Archive declara Public Domain / Creative Commons publicdomain; o MP4 inclui áudio AAC-LC.", "public-domain", "https://archive.org/details/Neighbors", "https://archive.org/download/Neighbors/frigoNeighbors_512kb.mp4", "Assets/Movies/neighbors.jpg", "Comédia")
	};

	public static string CatalogUrlFile => Path.Combine(AppContext.BaseDirectory, "Streaming", "catalog-url.txt");

	private static HttpClient CreateMediaClient()
	{
		return new HttpClient(new HttpClientHandler
		{
			AllowAutoRedirect = true,
			ServerCertificateCustomValidationCallback = ValidateArchiveCertificate
		})
		{
			Timeout = TimeSpan.FromSeconds(60L)
		};
	}

	private static HttpClient CreateCatalogClient()
	{
		// Catálogo e capas remotas. Redirects são necessários: as capas do
		// Internet Archive (archive.org/services/img/<id>) redirecionam para
		// servidores *.archive.org.
		return new HttpClient(new HttpClientHandler
		{
			AllowAutoRedirect = true,
			ServerCertificateCustomValidationCallback = ValidateCatalogCertificate
		})
		{
			Timeout = TimeSpan.FromSeconds(60L)
		};
	}

	private static bool ValidateArchiveCertificate(HttpRequestMessage request, X509Certificate2 certificate, X509Chain chain, SslPolicyErrors errors)
	{
		return ValidateTrustedCertificate(request, certificate, chain, errors, IsArchiveHost);
	}

	private static bool ValidateCatalogCertificate(HttpRequestMessage request, X509Certificate2 certificate, X509Chain chain, SslPolicyErrors errors)
	{
		// O catálogo padrão e as capas vivem em dois hosts conhecidos:
		// o GitHub Pages do projeto (catálogo) e o Internet Archive (capas).
		// Só esses hosts ganham a tolerância de cadeia descrita abaixo;
		// qualquer outro host de catálogo/capa precisa de TLS válido no Xbox.
		return ValidateTrustedCertificate(request, certificate, chain, errors,
			host => IsArchiveHost(host) || string.Equals(host, CatalogHost, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Tolerância de TLS herdada da 0.3.x: aceita apenas erros de cadeia
	/// (raiz não confiável, cadeia parcial ou validade temporal) em hosts
	/// explicitamente confiáveis, porque a loja de raízes do Xbox 360 é
	/// antiga. Erro de nome, certificado ausente ou qualquer outro erro
	/// continua rejeitando a conexão. Não é "aceitar qualquer certificado".
	/// </summary>
	private static bool ValidateTrustedCertificate(HttpRequestMessage request, X509Certificate2 certificate, X509Chain chain, SslPolicyErrors errors, Func<string, bool> isTrustedHost)
	{
		if (errors == SslPolicyErrors.None)
		{
			return true;
		}
		if (certificate == null || request.RequestUri == null)
		{
			return false;
		}
		if ((errors & (SslPolicyErrors.RemoteCertificateNotAvailable | SslPolicyErrors.RemoteCertificateNameMismatch)) != SslPolicyErrors.None)
		{
			return false;
		}
		if ((errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != SslPolicyErrors.None || (errors & SslPolicyErrors.RemoteCertificateChainErrors) == 0)
		{
			return false;
		}
		if (request.RequestUri.Scheme != Uri.UriSchemeHttps || !isTrustedHost(request.RequestUri.Host))
		{
			return false;
		}
		if (chain?.ChainStatus == null || chain.ChainStatus.Length == 0)
		{
			return false;
		}
		X509ChainStatus[] chainStatus = chain.ChainStatus;
		for (int i = 0; i < chainStatus.Length; i++)
		{
			X509ChainStatus x509ChainStatus = chainStatus[i];
			if (x509ChainStatus.Status != X509ChainStatusFlags.NoError && (x509ChainStatus.Status & ~(X509ChainStatusFlags.NotTimeValid | X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain)) != X509ChainStatusFlags.NoError)
			{
				return false;
			}
		}
		return chain.ChainStatus.Any((X509ChainStatus status) => (status.Status & (X509ChainStatusFlags.NotTimeValid | X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain)) != 0);
	}

	private static bool IsArchiveHost(string host)
	{
		if (!string.Equals(host, "archive.org", StringComparison.OrdinalIgnoreCase))
		{
			return host.EndsWith(".archive.org", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	/// <summary>
	/// Resolve a URL do catálogo: Streaming/catalog-url.txt sobrescreve o
	/// padrão quando contém uma URL http/https; "off"/"desligado" desliga o
	/// catálogo remoto. Sem arquivo (caso normal), vale o catálogo padrão
	/// no GitHub Pages do projeto. Retorna null quando desligado/inválido.
	/// </summary>
	private static Uri ResolveCatalogUri(out string problem)
	{
		problem = null;
		try
		{
			if (File.Exists(CatalogUrlFile))
			{
				string text = File.ReadAllText(CatalogUrlFile).Trim();
				if (text.Length > 0)
				{
					if (string.Equals(text, "off", StringComparison.OrdinalIgnoreCase) ||
						string.Equals(text, "desligado", StringComparison.OrdinalIgnoreCase))
					{
						return null;
					}
					if (TryHttpUri(text, out var custom))
					{
						return custom;
					}
					problem = "a URL em Streaming/catalog-url.txt precisa começar com http:// ou https://";
					return null;
				}
			}
		}
		catch (Exception ex)
		{
			problem = "não foi possível ler Streaming/catalog-url.txt: " + ex.GetBaseException().Message;
			return null;
		}
		TryHttpUri(DefaultCatalogUrl, out var fallback);
		return fallback;
	}

	public static async Task<StreamingCatalogResult> LoadCatalogAsync()
	{
		Uri uri = ResolveCatalogUri(out var problem);
		if (uri == null)
		{
			return BundledResult(problem == null
				? "Internet Archive · filmes gratuitos · domínio público"
				: "Catálogo-base do Internet Archive disponível; " + problem + ".");
		}
		try
		{
			using (HttpResponseMessage response = await CatalogHttp.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead))
			{
				response.EnsureSuccessStatusCode();
				long? contentLength = response.Content.Headers.ContentLength;
				if (contentLength.HasValue)
				{
					long valueOrDefault = contentLength.GetValueOrDefault();
					if (valueOrDefault > 1000000)
					{
						throw new InvalidDataException("O catálogo excede o limite de 1 MB.");
					}
				}
				StreamingCatalogResult result;
				await using (Stream source = await response.Content.ReadAsStreamAsync())
				{
					using MemoryStream body = new MemoryStream();
					byte[] buffer = new byte[8192];
					int num;
					while ((num = await source.ReadAsync(buffer.AsMemory(0, buffer.Length))) > 0)
					{
						if (body.Length + num > 1000000)
						{
							throw new InvalidDataException("O catálogo excede o limite de 1 MB.");
						}
						await body.WriteAsync(buffer.AsMemory(0, num));
					}
					List<StreamingMovie> remote = ParseCatalog(body.ToArray());
					// Mescla preservando a ordem do catálogo remoto (é ela que
					// define a ordem dentro de cada fileira, ex.: Destaques).
					// Em caso de id repetido, o filme embutido vence, como na
					// 0.3.x; embutidos ausentes do catálogo entram no fim.
					Dictionary<string, StreamingMovie> bundledById = BundledMovies.ToDictionary(
						movie => movie.Id, StringComparer.OrdinalIgnoreCase);
					List<StreamingMovie> list = new List<StreamingMovie>();
					HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
					foreach (StreamingMovie movie in remote)
					{
						if (seen.Add(movie.Id))
						{
							list.Add(bundledById.TryGetValue(movie.Id, out var bundled) ? bundled : movie);
						}
					}
					foreach (StreamingMovie movie in BundledMovies)
					{
						if (seen.Add(movie.Id))
						{
							list.Add(movie);
						}
					}
					result = new StreamingCatalogResult(list, $"Internet Archive + catálogo conectado · {list.Count} filmes");
				}
				return result;
			}
		}
		catch (Exception ex)
		{
			// Rede fora, catálogo inválido ou host inacessível: a área FILMES
			// continua funcionando com os filmes embutidos.
			string text2 = ex.GetBaseException().Message;
			if (text2.Length > 120)
			{
				text2 = text2.Substring(0, 117) + "...";
			}
			return BundledResult("Catálogo-base gratuito disponível; o catálogo online não respondeu: " + text2);
		}
	}

	private static StreamingCatalogResult BundledResult(string message)
	{
		int count = BundledMovies.Count;
		string value = ((count == 1) ? "filme" : "filmes");
		return new StreamingCatalogResult(BundledMovies.ToList(), $"{message} · {count} {value}");
	}

	/// <summary>
	/// Formato do catálogo:
	/// v1 (0.3.x): id, title, year, description, rights, sourceUrl,
	///             streamUrl, poster (arquivo local em Assets/Movies).
	/// v2 (0.4.0): tudo do v1 + campos opcionais "category" (fileira na UI,
	///             até 40 chars) e "posterUrl" (capa remota http/https).
	/// Um catálogo v1 continua aceito; um v2 sem os campos novos também.
	/// Por compatibilidade com rascunhos do catálogo, se "poster" contiver
	/// uma URL http/https ela é tratada como "posterUrl".
	/// </summary>
	private static List<StreamingMovie> ParseCatalog(byte[] bytes)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(bytes);
		JsonElement rootElement = jsonDocument.RootElement;
		if (!rootElement.TryGetProperty("version", out var value) || !value.TryGetInt32(out var value2) || (value2 != 1 && value2 != 2))
		{
			throw new InvalidDataException("O catálogo precisa usar a versão de formato 1 ou 2.");
		}
		if (!rootElement.TryGetProperty("movies", out var value3) || value3.ValueKind != JsonValueKind.Array)
		{
			throw new InvalidDataException("O catálogo precisa ter uma lista 'movies'.");
		}
		List<StreamingMovie> list = new List<StreamingMovie>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (JsonElement item in value3.EnumerateArray())
		{
			if (item.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			string text = ReadString(item, "id");
			string text2 = ReadString(item, "title");
			string text3 = ReadString(item, "streamUrl");
			string text4 = ReadString(item, "rights").ToLowerInvariant();
			string text5 = ReadString(item, "sourceUrl");
			bool rightsOk = text4 == "public-domain" || text4 == "authorized";
			bool sourceOk = text4 != "public-domain" || TryHttpUri(text5, out _);
			if (text.Length != 0 && text.Length <= 80 && text2.Length != 0 && text2.Length <= 120 && hashSet.Add(text) && TryHttpUri(text3, out _) && rightsOk && sourceOk)
			{
				JsonElement value4;
				int value5;
				int? year = ((item.TryGetProperty("year", out value4) && value4.TryGetInt32(out value5)) ? new int?(value5) : ((int?)null));
				string text6 = ReadString(item, "description");
				if (text6.Length > 280)
				{
					text6 = text6.Substring(0, 277) + "...";
				}
				string posterField = ReadString(item, "poster");
				string posterUrl = SafePosterUrl(ReadString(item, "posterUrl"));
				string posterPath = string.Empty;
				if (posterUrl.Length == 0 && TryHttpUri(posterField, out _))
				{
					// Rascunhos do catálogo colocaram a URL da capa em "poster".
					posterUrl = SafePosterUrl(posterField);
				}
				else
				{
					posterPath = SafeLocalPoster(posterField);
				}
				string category = ReadString(item, "category");
				if (category.Length > 40)
				{
					category = category.Substring(0, 40).Trim();
				}
				list.Add(new StreamingMovie(text, text2, year, text6, text4, text5, text3, posterPath, category, posterUrl));
			}
		}
		return list;
	}

	private static string SafeLocalPoster(string value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return string.Empty;
		}
		string fileName = Path.GetFileName(value.Trim());
		string extension = Path.GetExtension(fileName);
		if (!string.Equals(fileName, value.Trim(), StringComparison.Ordinal) || (!extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".png", StringComparison.OrdinalIgnoreCase)))
		{
			return string.Empty;
		}
		return Path.Combine("Assets", "Movies", fileName);
	}

	/// <summary>
	/// Capa remota só é aceita dos hosts conhecidos do projeto
	/// (Internet Archive e o GitHub Pages do catálogo). Isso evita que um
	/// catálogo aponte o Xbox para baixar imagens de hosts arbitrários e
	/// garante que a tolerância de TLS cubra exatamente esses hosts.
	/// </summary>
	private static string SafePosterUrl(string value)
	{
		if (value.Length == 0 || value.Length > 500 || !TryHttpUri(value, out var uri))
		{
			return string.Empty;
		}
		if (!IsArchiveHost(uri.Host) && !string.Equals(uri.Host, CatalogHost, StringComparison.OrdinalIgnoreCase))
		{
			return string.Empty;
		}
		return value;
	}

	/// <summary>
	/// Baixa os bytes de uma capa remota (teto de 512 KB). Retorna null em
	/// qualquer falha — capa é decorativa e nunca pode travar a navegação.
	/// </summary>
	public static async Task<byte[]> DownloadPosterAsync(string posterUrl)
	{
		if (SafePosterUrl(posterUrl ?? string.Empty).Length == 0)
		{
			return null;
		}
		try
		{
			using HttpResponseMessage response = await CatalogHttp.GetAsync(posterUrl, HttpCompletionOption.ResponseHeadersRead);
			response.EnsureSuccessStatusCode();
			long? contentLength = response.Content.Headers.ContentLength;
			if (contentLength.HasValue && contentLength.Value > MaxPosterBytes)
			{
				return null;
			}
			await using Stream source = await response.Content.ReadAsStreamAsync();
			using MemoryStream body = new MemoryStream();
			byte[] buffer = new byte[8192];
			int num;
			while ((num = await source.ReadAsync(buffer.AsMemory(0, buffer.Length))) > 0)
			{
				if (body.Length + num > MaxPosterBytes)
				{
					return null;
				}
				await body.WriteAsync(buffer.AsMemory(0, num));
			}
			return body.Length > 0 ? body.ToArray() : null;
		}
		catch (Exception ex)
		{
			Console.WriteLine("Reel360: could not download poster " + posterUrl + ": " + ex.GetBaseException().Message);
			return null;
		}
	}

	public static Task<MediaPlayer> OpenAsync(string streamUrl)
	{
		return Task.Run(() => MediaPlayer.Open(streamUrl, FetchMedia));
	}

	private static void FetchMedia(MediaFetch fetch)
	{
		try
		{
			FetchMediaCore(fetch);
		}
		catch (OperationCanceledException) when (fetch.Cancelled.IsCancellationRequested)
		{
		}
	}

	private static void FetchMediaCore(MediaFetch fetch)
	{
		if (fetch.Cancelled.IsCancellationRequested)
		{
			return;
		}
		if (!TryHttpUri(fetch.Url, out var uri))
		{
			throw new InvalidDataException("O servidor informou uma URL de mídia inválida.");
		}
		long num = Math.Max(0L, fetch.Offset);
		long end = fetch.End;
		long num2 = ((end >= 0) ? Math.Max(0L, end - num) : long.MaxValue);
		if (num2 == 0L)
		{
			fetch.Start(-1L);
			return;
		}
		using HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, uri);
		bool flag = num > 0 || end >= 0;
		if (flag)
		{
			httpRequestMessage.Headers.Range = new RangeHeaderValue(num, (end >= 0) ? new long?(Math.Max(num, end - 1)) : ((long?)null));
		}
		using HttpResponseMessage httpResponseMessage = MediaHttp.SendAsync(httpRequestMessage, HttpCompletionOption.ResponseHeadersRead, fetch.Cancelled).GetAwaiter().GetResult();
		httpResponseMessage.EnsureSuccessStatusCode();
		if (flag && httpResponseMessage.StatusCode != HttpStatusCode.PartialContent)
		{
			throw new HttpRequestException("O servidor ignorou byte-range; o player precisa de HTTP 206 para buscar e ler por blocos.");
		}
		if (httpResponseMessage.StatusCode == HttpStatusCode.PartialContent)
		{
			long? num3 = httpResponseMessage.Content.Headers.ContentRange?.From;
			if (!num3.HasValue || num3.Value != num)
			{
				throw new HttpRequestException("O servidor enviou um Content-Range ausente ou diferente do offset solicitado.");
			}
		}
		long size = httpResponseMessage.Content.Headers.ContentRange?.Length ?? httpResponseMessage.Content.Headers.ContentLength ?? (-1);
		fetch.Start(size);
		using Stream stream = httpResponseMessage.Content.ReadAsStreamAsync(fetch.Cancelled).GetAwaiter().GetResult();
		byte[] array = new byte[65536];
		long num4 = 0L;
		while (!fetch.Cancelled.IsCancellationRequested && num4 < num2)
		{
			int length = (int)Math.Min(array.Length, num2 - num4);
			int result = stream.ReadAsync(array.AsMemory(0, length), fetch.Cancelled).AsTask().GetAwaiter()
				.GetResult();
			if (result <= 0)
			{
				break;
			}
			fetch.Write(array.AsSpan(0, result));
			num4 += result;
		}
	}

	private static string ReadString(JsonElement element, string property)
	{
		if (!element.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return string.Empty;
		}
		return (value.GetString() ?? string.Empty).Trim();
	}

	private static bool TryHttpUri(string value, out Uri uri)
	{
		if (Uri.TryCreate(value, UriKind.Absolute, out uri))
		{
			if (!(uri.Scheme == Uri.UriSchemeHttp))
			{
				return uri.Scheme == Uri.UriSchemeHttps;
			}
			return true;
		}
		return false;
	}
}
