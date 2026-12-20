using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Reel360;

internal static class UpdateService
{
	public const string CurrentVersion = "0.4.0";

	private const string ManifestUrl = "https://ruangomes5225-bot.github.io/Reel360-Releases/manifest-v2.json";

	private const string PagesHost = "ruangomes5225-bot.github.io";

	private const string ReleaseHost = "github.com";

	private const string ReleaseAssetsHost = "release-assets.githubusercontent.com";

	private const string PublicKeyPem = "-----BEGIN PUBLIC KEY-----\nMIICIjANBgkqhkiG9w0BAQEFAAOCAg8AMIICCgKCAgEAsy2GUCWGaXHbtbTSI3s6\n7FClCSDYHCdk0l12pn9VlD/df0Yc5e3IZu+AH7UjowkfGTk/V4syMmVsjiungU4X\nq40uekdsoJXEvqK8suQf8GDkoD/6w30Rlod+pIv1E9PTp96JR3BNT7T+IlfpITcW\nU1TQGh/BfeKDkywNuCNnO6QZuB3K9XxdeHQZiWO9NlyW+qBcHlYZIJ9VKda8Px2f\nmuORJwOx9smQQFnzdXOZQbC7nobiSbi7EPLEPh5bQzCVl3pRxEBIBByT4DHUgJZ2\n2nyWRal+qL5Y8SaQkh224635aLmRSlOuwcAUaa2sfwNO+BoStyT9dRwN+qO42kQO\nFMVRTcLLhjXPZeyfdoNPM/otFlyOEEuuC8/S2HlhAtqAQlP1vlS/jCcnAqiKsidP\nAOHP52O6UJgQwtnZjfQ9vAM6aD985hWWtBhydnOqXoRXleYM+SM8ZX3xMn9Vn12M\nGLMWmbfGCelzqVU43StnZDePIUsD1KA8bGljt8wVgaPqm84vRJsqZqeEi4VzCqhU\nvLq9h+AfQoD8hgKY9Wncfgevr37NhFk7nF+7J6rIE9ZBAg9iKMfUF5XuTY2/cSQX\n3JuA0KzxUefD9vOT7qkPW71+c8bAcqA/L7oDOL63zgwJhRDHKl3u0T5kdSk4vVwU\nuPQsyNPqEm3Z4LuT098WAokCAwEAAQ==\n-----END PUBLIC KEY-----";

	private static readonly HashSet<string> UpdateHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ruangomes5225-bot.github.io", "github.com", "release-assets.githubusercontent.com" };

	private static readonly HttpClient Http = CreateHttpClient();

	private static readonly HttpClient PackageHttp = CreateHttpClient();

	private static readonly Version InstalledVersion = Version.Parse("0.4.0");

	private static HttpClient CreateHttpClient()
	{
		return new HttpClient(new HttpClientHandler
		{
			AllowAutoRedirect = false,
			ServerCertificateCustomValidationCallback = ValidateUpdateCertificate
		})
		{
			Timeout = TimeSpan.FromSeconds(90L)
		};
	}

	private static bool ValidateUpdateCertificate(HttpRequestMessage request, X509Certificate2 certificate, X509Chain chain, SslPolicyErrors errors)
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
		if (request.RequestUri.Scheme != Uri.UriSchemeHttps || !UpdateHosts.Contains(request.RequestUri.Host))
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

	public static async Task<Reel360Update> CheckAsync()
	{
		using HttpResponseMessage response = await Http.GetAsync("https://ruangomes5225-bot.github.io/Reel360-Releases/manifest-v2.json");
		if (!IsExpectedManifestUri(response.RequestMessage?.RequestUri))
		{
			throw new InvalidDataException("O manifesto não foi solicitado pelo endereço GitHub Pages esperado.");
		}
		response.EnsureSuccessStatusCode();
		long? contentLength = response.Content.Headers.ContentLength;
		if (contentLength.HasValue)
		{
			long valueOrDefault = contentLength.GetValueOrDefault();
			if (valueOrDefault > 32768)
			{
				throw new InvalidDataException("O manifesto de atualização excede o tamanho permitido.");
			}
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		string? obj = jsonDocument.RootElement.GetProperty("payload").GetString() ?? throw new InvalidDataException("Manifesto sem payload.");
		byte[] signature = Convert.FromBase64String(jsonDocument.RootElement.GetProperty("signature").GetString() ?? throw new InvalidDataException("Manifesto sem assinatura."));
		if (!VerifyManifestSignature(obj, signature))
		{
			throw new CryptographicException("A assinatura do manifesto Reel360 não foi validada.");
		}
		using JsonDocument jsonDocument2 = JsonDocument.Parse(obj);
		JsonElement rootElement = jsonDocument2.RootElement;
		if (!string.Equals(rootElement.GetProperty("product").GetString(), "Reel360", StringComparison.Ordinal))
		{
			throw new InvalidDataException("O manifesto é de outro aplicativo.");
		}
		string text = rootElement.GetProperty("version").GetString() ?? throw new InvalidDataException("Manifesto sem versão.");
		if (!Version.TryParse(text, out Version result) || result.ToString() != text)
		{
			throw new InvalidDataException("Versão inválida no manifesto.");
		}
		string packageUrl = rootElement.GetProperty("packageUrl").GetString() ?? throw new InvalidDataException("Manifesto sem URL do pacote.");
		ValidateReleasePackageUrl(packageUrl, text);
		if (result <= InstalledVersion)
		{
			return null;
		}
		string text2 = rootElement.GetProperty("sha256").GetString()?.ToLowerInvariant() ?? throw new InvalidDataException("Manifesto sem hash SHA-256.");
		if (text2.Length != 64 || text2.Any((char c) => !Uri.IsHexDigit(c)))
		{
			throw new InvalidDataException("Hash SHA-256 inválido no manifesto.");
		}
		JsonElement value;
		string notes = (rootElement.TryGetProperty("notes", out value) ? (value.GetString() ?? string.Empty) : string.Empty);
		return new Reel360Update(text, packageUrl, text2, notes);
	}

	private static bool IsExpectedManifestUri(Uri uri)
	{
		if (uri != null && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.Equals(uri.Host, "ruangomes5225-bot.github.io", StringComparison.OrdinalIgnoreCase) && string.Equals(uri.AbsolutePath, "/Reel360-Releases/manifest-v2.json", StringComparison.Ordinal) && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query))
		{
			return string.IsNullOrEmpty(uri.Fragment);
		}
		return false;
	}

	private static Uri ValidateReleasePackageUrl(string packageUrl, string versionText)
	{
		if (!Version.TryParse(versionText, out Version result) || result.ToString() != versionText)
		{
			throw new InvalidDataException("Versão inválida na URL do pacote.");
		}
		string b = $"/ruangomes5225-bot/Reel360-Releases/releases/download/v{versionText}/Reel360-{versionText}-Xbox360.zip";
		if (!Uri.TryCreate(packageUrl, UriKind.Absolute, out Uri result2) || result2.Scheme != Uri.UriSchemeHttps || !result2.IsDefaultPort || !string.Equals(result2.Host, "github.com", StringComparison.OrdinalIgnoreCase) || !string.Equals(result2.AbsolutePath, b, StringComparison.Ordinal) || !string.IsNullOrEmpty(result2.UserInfo) || !string.IsNullOrEmpty(result2.Query) || !string.IsNullOrEmpty(result2.Fragment))
		{
			throw new InvalidDataException("O pacote precisa usar a URL estável do Release público Reel360 esperado.");
		}
		return result2;
	}

	private static bool IsRedirectStatus(HttpStatusCode status)
	{
		if (status != HttpStatusCode.MovedPermanently && status != HttpStatusCode.Found && status != HttpStatusCode.SeeOther && status != HttpStatusCode.TemporaryRedirect)
		{
			return status == HttpStatusCode.PermanentRedirect;
		}
		return true;
	}

	private static bool IsAllowedPackageEndpoint(Uri uri, bool redirected)
	{
		if (uri != null && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment))
		{
			if (!redirected)
			{
				if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
				{
					return string.Equals(uri.Host, "release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
				}
				return true;
			}
			return string.Equals(uri.Host, "release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static async Task<HttpResponseMessage> GetPackageResponseAsync(Uri initialUri)
	{
		Uri current = initialUri;
		bool redirected = false;
		int redirects = 0;
		while (true)
		{
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, current);
			HttpResponseMessage httpResponseMessage = await PackageHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
			if (!IsRedirectStatus(httpResponseMessage.StatusCode))
			{
				if (!IsAllowedPackageEndpoint(current, redirected))
				{
					httpResponseMessage.Dispose();
					throw new InvalidDataException("O endpoint final do pacote não é permitido.");
				}
				return httpResponseMessage;
			}
			if (redirects >= 5 || httpResponseMessage.Headers.Location == null || !Uri.TryCreate(current, httpResponseMessage.Headers.Location, out Uri result) || !IsAllowedPackageEndpoint(result, redirected: true))
			{
				httpResponseMessage.Dispose();
				throw new InvalidDataException("O redirecionamento do pacote excedeu o limite ou não usa HTTPS no host de assets permitido.");
			}
			httpResponseMessage.Dispose();
			current = result;
			redirected = true;
			redirects++;
		}
	}

	private static bool VerifyManifestSignature(string payload, byte[] signature)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(payload);
		using RSA rSA = RSA.Create();
		rSA.ImportFromPem("-----BEGIN PUBLIC KEY-----\nMIICIjANBgkqhkiG9w0BAQEFAAOCAg8AMIICCgKCAgEAsy2GUCWGaXHbtbTSI3s6\n7FClCSDYHCdk0l12pn9VlD/df0Yc5e3IZu+AH7UjowkfGTk/V4syMmVsjiungU4X\nq40uekdsoJXEvqK8suQf8GDkoD/6w30Rlod+pIv1E9PTp96JR3BNT7T+IlfpITcW\nU1TQGh/BfeKDkywNuCNnO6QZuB3K9XxdeHQZiWO9NlyW+qBcHlYZIJ9VKda8Px2f\nmuORJwOx9smQQFnzdXOZQbC7nobiSbi7EPLEPh5bQzCVl3pRxEBIBByT4DHUgJZ2\n2nyWRal+qL5Y8SaQkh224635aLmRSlOuwcAUaa2sfwNO+BoStyT9dRwN+qO42kQO\nFMVRTcLLhjXPZeyfdoNPM/otFlyOEEuuC8/S2HlhAtqAQlP1vlS/jCcnAqiKsidP\nAOHP52O6UJgQwtnZjfQ9vAM6aD985hWWtBhydnOqXoRXleYM+SM8ZX3xMn9Vn12M\nGLMWmbfGCelzqVU43StnZDePIUsD1KA8bGljt8wVgaPqm84vRJsqZqeEi4VzCqhU\nvLq9h+AfQoD8hgKY9Wncfgevr37NhFk7nF+7J6rIE9ZBAg9iKMfUF5XuTY2/cSQX\n3JuA0KzxUefD9vOT7qkPW71+c8bAcqA/L7oDOL63zgwJhRDHKl3u0T5kdSk4vVwU\nuPQsyNPqEm3Z4LuT098WAokCAwEAAQ==\n-----END PUBLIC KEY-----".AsSpan());
		return rSA.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
	}

	public static async Task<int> DownloadAndInstallAsync(Reel360Update release, IProgress<UpdateProgress> progress = null)
	{
		Uri initialUri = ValidateReleasePackageUrl(release.PackageUrl, release.Version);
		string appRoot = Path.GetFullPath(AppContext.BaseDirectory);
		string work = Path.Combine(appRoot, "updates");
		string stage = Path.Combine(work, "stage");
		string backup = Path.Combine(work, "backup");
		string package = Path.Combine(work, "Reel360-update.zip");
		Directory.CreateDirectory(work);
		if (Directory.Exists(stage))
		{
			Directory.Delete(stage, recursive: true);
		}
		if (Directory.Exists(backup))
		{
			Directory.Delete(backup, recursive: true);
		}
		if (File.Exists(package))
		{
			File.Delete(package);
		}
		Directory.CreateDirectory(stage);
		using (HttpResponseMessage response = await GetPackageResponseAsync(initialUri))
		{
			response.EnsureSuccessStatusCode();
			long? contentLength = response.Content.Headers.ContentLength;
			if (contentLength.HasValue)
			{
				long valueOrDefault = contentLength.GetValueOrDefault();
				if (valueOrDefault > 250000000)
				{
					throw new InvalidDataException("O pacote ultrapassa o limite de 250 MB.");
				}
			}
			long totalBytes = response.Content.Headers.ContentLength.GetValueOrDefault();
			progress?.Report(new UpdateProgress("Baixando pacote", 0L, totalBytes, "Recebendo dados"));
			await using Stream source = await response.Content.ReadAsStreamAsync();
			await using FileStream destination = new FileStream(package, FileMode.Create, FileAccess.Write, FileShare.None);
			byte[] buffer = new byte[65536];
			long downloaded = 0L;
			DateTime lastReport = DateTime.MinValue;
			int num;
			while ((num = await source.ReadAsync(buffer.AsMemory(0, buffer.Length))) > 0)
			{
				downloaded += num;
				if (downloaded > 250000000)
				{
					throw new InvalidDataException("O pacote ultrapassa o limite de 250 MB.");
				}
				await destination.WriteAsync(buffer.AsMemory(0, num));
				if ((DateTime.UtcNow - lastReport).TotalMilliseconds >= 150.0)
				{
					progress?.Report(new UpdateProgress("Baixando pacote", downloaded, totalBytes, "Recebendo dados"));
					lastReport = DateTime.UtcNow;
				}
			}
			progress?.Report(new UpdateProgress("Download concluído", downloaded, (totalBytes > 0) ? totalBytes : downloaded, "Pacote recebido"));
		}
		progress?.Report(new UpdateProgress("Verificando integridade", 0L, 1L, "SHA-256"));
		string a;
		using (FileStream inputStream = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			using SHA256 sHA = SHA256.Create();
			a = Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
		}
		if (!string.Equals(a, release.Sha256, StringComparison.Ordinal))
		{
			throw new CryptographicException("O hash do pacote baixado não corresponde ao manifesto assinado.");
		}
		progress?.Report(new UpdateProgress("Integridade validada", 1L, 1L, "SHA-256 conferido"));
		List<string> files = new List<string>();
		HashSet<string> seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		long extractedBytes = 0L;
		bool preserveLibrary = Directory.Exists(Path.Combine(appRoot, "Library"));
		using (ZipArchive archive = ZipFile.OpenRead(package))
		{
			if (archive.Entries.Count > 4096)
			{
				throw new InvalidDataException("O ZIP contém arquivos demais.");
			}
			ZipArchiveEntry[] entries = archive.Entries.Where((ZipArchiveEntry entry) => !entry.FullName.Replace('\\', '/').EndsWith("/", StringComparison.Ordinal)).ToArray();
			int num2 = 0;
			ZipArchiveEntry[] array = entries;
			foreach (ZipArchiveEntry zipArchiveEntry in array)
			{
				string text = zipArchiveEntry.FullName.Replace('\\', '/');
				if (!text.StartsWith("Reel360/", StringComparison.Ordinal))
				{
					throw new InvalidDataException("O ZIP contém um caminho fora da pasta Reel360.");
				}
				string relative = text.Substring("Reel360/".Length);
				if (relative.Length == 0 || relative.EndsWith("/", StringComparison.Ordinal))
				{
					continue;
				}
				if (relative.Split('/').Any((string s) => s.Length == 0 || s == "." || s == ".." || s.Contains(':')) || relative.StartsWith("/", StringComparison.Ordinal))
				{
					throw new InvalidDataException("O ZIP contém um caminho inválido.");
				}
				if (!seenFiles.Add(relative))
				{
					throw new InvalidDataException("O ZIP contém caminhos duplicados.");
				}
				if (zipArchiveEntry.Length < 0 || zipArchiveEntry.Length > 250000000 || extractedBytes + zipArchiveEntry.Length > 500000000)
				{
					throw new InvalidDataException("O conteúdo descompactado excede o limite permitido.");
				}
				extractedBytes += zipArchiveEntry.Length;
				string normalized = relative.Replace('/', Path.DirectorySeparatorChar);
				bool flag = preserveLibrary && IsBundledLibrarySample(relative);
				if (preserveLibrary && normalized.StartsWith("Library" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && (!flag || File.Exists(Path.Combine(appRoot, normalized))))
				{
					continue;
				}
				string fullPath = Path.GetFullPath(Path.Combine(stage, normalized));
				string value = Path.GetFullPath(stage) + Path.DirectorySeparatorChar;
				if (!fullPath.StartsWith(value, StringComparison.OrdinalIgnoreCase))
				{
					throw new InvalidDataException("O ZIP contém um caminho fora da área temporária.");
				}
				Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
				using Stream source = zipArchiveEntry.Open();
				using FileStream destination = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None);
				await source.CopyToAsync(destination);
				files.Add(normalized);
				num2++;
				progress?.Report(new UpdateProgress("Preparando arquivos", num2, entries.Length, Path.GetFileName(relative)));
			}
		}
		if (!files.Contains<string>("default.xex", StringComparer.OrdinalIgnoreCase) || !files.Contains<string>("Reel360.dll", StringComparer.OrdinalIgnoreCase) || !files.Contains<string>("adkmedia.dll", StringComparer.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("O pacote não contém os arquivos essenciais do Reel360.");
		}
		Directory.CreateDirectory(backup);
		List<string> list = new List<string>();
		try
		{
			List<string> list2 = files.OrderBy((string f) => IsLoadedOrBootFile(f) ? 1 : 0).ThenBy<string, string>((string f) => f, StringComparer.OrdinalIgnoreCase).ToList();
			for (int num4 = 0; num4 < list2.Count; num4++)
			{
				string text2 = list2[num4];
				string sourceFileName = Path.Combine(stage, text2);
				string text3 = Path.Combine(appRoot, text2);
				string text4 = Path.Combine(backup, text2);
				bool flag2 = preserveLibrary && IsBundledLibrarySample(text2);
				if (!flag2 || !File.Exists(text3))
				{
					Directory.CreateDirectory(Path.GetDirectoryName(text3));
					if (File.Exists(text3))
					{
						Directory.CreateDirectory(Path.GetDirectoryName(text4));
						File.Copy(text3, text4, overwrite: true);
					}
					if (flag2)
					{
						File.Copy(sourceFileName, text3, overwrite: false);
						list.Add(text2);
					}
					else
					{
						list.Add(text2);
						File.Copy(sourceFileName, text3, overwrite: true);
					}
					progress?.Report(new UpdateProgress("Aplicando arquivos", num4 + 1, list2.Count, Path.GetFileName(text2)));
				}
			}
			File.WriteAllText(Path.Combine(work, "installed-version.txt"), release.Version);
		}
		catch (Exception innerException)
		{
			foreach (string item in list.AsEnumerable().Reverse())
			{
				string text5 = Path.Combine(appRoot, item);
				string text6 = Path.Combine(backup, item);
				try
				{
					if (File.Exists(text6))
					{
						File.Copy(text6, text5, overwrite: true);
					}
					else if (File.Exists(text5))
					{
						File.Delete(text5);
					}
				}
				catch
				{
				}
			}
			throw new IOException("A instalação falhou; o Reel360 restaurou os arquivos anteriores quando possível.", innerException);
		}
		Directory.Delete(stage, recursive: true);
		File.Delete(package);
		return files.Count;
	}

	private static bool IsBundledLibrarySample(string relative)
	{
		string text = relative.Replace('\\', '/');
		if (!text.StartsWith("Library/", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string fileName = Path.GetFileName(text);
		string extension = Path.GetExtension(fileName);
		if (text.StartsWith("Library/Reels/", StringComparison.OrdinalIgnoreCase))
		{
			if (fileName.StartsWith("Reel360-Reel-", StringComparison.OrdinalIgnoreCase))
			{
				return extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		if (fileName.StartsWith("PD-", StringComparison.OrdinalIgnoreCase))
		{
			if (!extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase))
			{
				return fileName.Equals("PD-SOURCES.txt", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	private static bool IsLoadedOrBootFile(string relative)
	{
		if (!string.Equals(relative, "Reel360.dll", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(relative, "default.xex", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}
}
