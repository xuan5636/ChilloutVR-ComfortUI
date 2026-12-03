using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace ComfortUI;

internal static class Easter67Media
{
	private const string PublicSong = "https://music.163.com/song/media/outer/url?id=3342301115.mp3";

	private const long MaximumAudioBytes = 16777216L;

	internal static async Task<string> ResolveAsync(CancellationToken cancellation)
	{
		using HttpClientHandler handler = new HttpClientHandler
		{
			AllowAutoRedirect = false,
			UseCookies = false,
			UseProxy = true,
			MaxResponseHeadersLength = 16
		};
		using HttpClient client = new HttpClient(handler)
		{
			Timeout = TimeSpan.FromSeconds(10.0)
		};
		using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
		lifetime.CancelAfter(TimeSpan.FromSeconds(10.0));
		Uri current = Normalize(new Uri("https://music.163.com/song/media/outer/url?id=3342301115.mp3"));
		int redirects = 0;
		while (true)
		{
			lifetime.Token.ThrowIfCancellationRequested();
			using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, current))
			{
				request.Headers.Referrer = new Uri("https://music.163.com/");
				request.Headers.UserAgent.ParseAdd("ComfortUI/0.6.7");
				request.Headers.Range = new RangeHeaderValue(0L, 0L);
				using HttpResponseMessage httpResponseMessage = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, lifetime.Token).ConfigureAwait(continueOnCapturedContext: false);
				int statusCode = (int)httpResponseMessage.StatusCode;
				if (statusCode != 301 && statusCode != 302 && statusCode != 303 && statusCode != 307 && statusCode != 308)
				{
					if (httpResponseMessage.StatusCode != HttpStatusCode.OK && httpResponseMessage.StatusCode != HttpStatusCode.PartialContent)
					{
						throw new InvalidDataException("Song unavailable.");
					}
					HttpContent content = httpResponseMessage.Content;
					string a = content?.Headers.ContentType?.MediaType;
					if (!string.Equals(a, "audio/mpeg", StringComparison.OrdinalIgnoreCase) && !string.Equals(a, "audio/mp3", StringComparison.OrdinalIgnoreCase) && !string.Equals(a, "audio/x-mpeg", StringComparison.OrdinalIgnoreCase))
					{
						throw new InvalidDataException("Song audio unavailable.");
					}
					if (!(content.Headers.ContentLength > 16777216))
					{
						ContentRangeHeaderValue contentRange = content.Headers.ContentRange;
						if (contentRange == null || !(contentRange.Length > 16777216))
						{
							return current.AbsoluteUri;
						}
					}
					throw new InvalidDataException("Song audio too large.");
				}
				if (redirects >= 3 || httpResponseMessage.Headers.Location == null)
				{
					throw new InvalidDataException("Song redirect unavailable.");
				}
				current = Normalize(new Uri(current, httpResponseMessage.Headers.Location));
			}
			redirects++;
		}
	}

	internal static Uri Normalize(Uri value)
	{
		if (value == null || !value.IsAbsoluteUri || (value.Scheme != Uri.UriSchemeHttp && value.Scheme != Uri.UriSchemeHttps) || !value.IsDefaultPort || value.UserInfo.Length != 0 || value.Fragment.Length != 0 || value.AbsoluteUri.Length > 4096)
		{
			throw new InvalidDataException("Song URL unavailable.");
		}
		string idnHost = value.IdnHost;
		if (!string.Equals(idnHost, "music.163.com", StringComparison.OrdinalIgnoreCase) && !idnHost.EndsWith(".music.163.com", StringComparison.OrdinalIgnoreCase) && !idnHost.EndsWith(".music.126.net", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("Song host unavailable.");
		}
		return new UriBuilder(value)
		{
			Scheme = Uri.UriSchemeHttps,
			Port = -1
		}.Uri;
	}
}
