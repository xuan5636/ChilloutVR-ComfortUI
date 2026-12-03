using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace ComfortUI;

internal static class BingTranslation
{
	private sealed class Session
	{
		internal string Ig;

		internal string Key;

		internal string Token;

		internal long Expires;
	}

	private static readonly ConditionalWeakTable<HttpClient, Session> Sessions = new ConditionalWeakTable<HttpClient, Session>();

	internal static async Task<string> Translate(HttpClient client, string text, string target, ContentTranslator.Options options, CancellationToken token, Action<string> diagnostic)
	{
		Session state = Sessions.GetValue(client, (HttpClient _) => new Session());
		if (state.Expires < Stopwatch.GetTimestamp())
		{
			using HttpRequestMessage pageRequest = new HttpRequestMessage(HttpMethod.Get, "https://www.bing.com/translator");
			pageRequest.Headers.UserAgent.ParseAdd("Mozilla/5.0 ComfortUI/0.5.1");
			string input = await TranslationProviders.Send(client, pageRequest, options, token, diagnostic).ConfigureAwait(continueOnCapturedContext: false);
			Match match = Regex.Match(input, "\\bIG:\\s*\"([A-Za-z0-9]+)\"");
			Match match2 = Regex.Match(input, "params_AbusePreventionHelper\\s*=\\s*(\\[[^;\\r\\n]+\\])");
			if (!match.Success || !match2.Success)
			{
				throw new ContentTranslator.Failure("blocked");
			}
			JArray jArray = JArray.Parse(match2.Groups[1].Value);
			if (jArray.Count < 2 || jArray[0].Type != JTokenType.Integer || jArray[1].Type != JTokenType.String)
			{
				throw new ContentTranslator.Failure("response");
			}
			state.Ig = match.Groups[1].Value;
			state.Key = jArray[0].ToString();
			state.Token = (string?)jArray[1];
			state.Expires = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 180;
		}
		using HttpRequestMessage translateRequest = new HttpRequestMessage(HttpMethod.Post, "https://www.bing.com/ttranslatev3?isVertical=1&IG=" + Uri.EscapeDataString(state.Ig) + "&IID=translator.5028.1");
		translateRequest.Headers.Referrer = new Uri("https://www.bing.com/translator");
		translateRequest.Content = new FormUrlEncodedContent(new Dictionary<string, string>
		{
			["fromLang"] = ((options.SourceLanguage == "auto") ? "auto-detect" : LanguageSupport.BingTarget(options.SourceLanguage)),
			["text"] = text,
			["to"] = LanguageSupport.BingTarget(target),
			["key"] = state.Key,
			["token"] = state.Token
		});
		try
		{
			string text2 = (string?)JArray.Parse(await TranslationProviders.Send(client, translateRequest, options, token, diagnostic).ConfigureAwait(continueOnCapturedContext: false))[0]?["translations"]?[0]?["text"];
			if (string.IsNullOrWhiteSpace(text2) || text2.Length > 24000)
			{
				throw new ContentTranslator.Failure("response");
			}
			return text2;
		}
		catch
		{
			state.Expires = 0L;
			throw;
		}
	}
}
