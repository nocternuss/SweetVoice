using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CanliCeviri;

internal static class SummaryService
{
	internal static string BuildRawTranscript(IEnumerable<HistoryRow> rows)
	{
		StringBuilder sb = new();
		foreach (HistoryRow r in rows)
		{
			string line = !string.IsNullOrWhiteSpace(r.TranslatedText) ? r.TranslatedText : r.OriginalText;
			if (string.IsNullOrWhiteSpace(line)) continue;
			sb.Append($"[{r.TimeStr}] {r.MetaTag}: {line}");
			if (!string.IsNullOrWhiteSpace(r.OriginalText) && !string.Equals(r.OriginalText, line, StringComparison.OrdinalIgnoreCase))
				sb.Append($" ({r.OriginalText})");
			sb.AppendLine();
		}
		return sb.ToString().Trim();
	}

	internal static string BuildLocalBrief(IReadOnlyList<HistoryRow> rows, string uiLang)
	{
		if (rows.Count == 0) return Loc.Get("summary_empty");
		var speakers = rows.Select(r => r.MetaTag.Split('·')[0].Trim()).Where(s => s.Length > 0).Distinct().ToList();
		var questions = rows.Where(r => (r.TranslatedText + " " + r.OriginalText).Contains('?'))
			.TakeLast(5).Select(r => "• " + (!string.IsNullOrWhiteSpace(r.TranslatedText) ? r.TranslatedText : r.OriginalText)).ToList();
		var recent = rows.TakeLast(6)
			.Select(r => $"• [{r.MetaTag.Split('·')[0].Trim()}] " + (!string.IsNullOrWhiteSpace(r.TranslatedText) ? r.TranslatedText : r.OriginalText)).ToList();

		StringBuilder sb = new();
		string header = uiLang == "tr" ? "Oturum Özeti (Yerel)" : uiLang == "fr" ? "Résumé de session (Local)" : "Session Brief (Local)";
		string stat = uiLang == "tr"
			? $"{rows.Count} satır · {speakers.Count} konuşmacı ({string.Join(", ", speakers.Take(6))})"
			: uiLang == "fr"
			? $"{rows.Count} lignes · {speakers.Count} intervenants ({string.Join(", ", speakers.Take(6))})"
			: $"{rows.Count} lines · {speakers.Count} speakers ({string.Join(", ", speakers.Take(6))})";
		sb.AppendLine(header);
		sb.AppendLine(stat);
		if (questions.Count > 0)
		{
			sb.AppendLine();
			sb.AppendLine(uiLang == "tr" ? "Sorular:" : uiLang == "fr" ? "Questions :" : "Questions:");
			foreach (string q in questions) sb.AppendLine(q);
		}
		sb.AppendLine();
		sb.AppendLine(uiLang == "tr" ? "Son Başlıklar:" : uiLang == "fr" ? "Points récents :" : "Recent Highlights:");
		foreach (string h in recent) sb.AppendLine(h);
		return sb.ToString().Trim();
	}

	internal static async Task<(string Summary, bool UsedAi)> SummarizeAsync(IReadOnlyList<HistoryRow> rows, AppSettings cfg, CancellationToken ct)
	{
		if (rows.Count == 0) return (Loc.Get("summary_empty"), false);
		string transcript = BuildRawTranscript(rows.TakeLast(120));
		if (transcript.Length > 14000) transcript = transcript[^14000..];
		string outLang = cfg.UiLanguage switch { "tr" => "Turkish", "fr" => "French", _ => "English" };

		if(cfg.OfflineTranslation)return (BuildLocalBrief(rows,cfg.UiLanguage),false);
		string groqKey = (cfg.GroqKey ?? "").Trim();
		string geminiKey = (cfg.GeminiKey ?? "").Trim();

		if (groqKey.Length > 10)
		{
			try
			{
				string? ai = await CallGroqSummaryAsync(groqKey, transcript, outLang, ct).ConfigureAwait(false);
				if (!string.IsNullOrWhiteSpace(ai)) return (ai.Trim(), true);
			}
			catch { }
		}
		if (geminiKey.Length > 10)
		{
			try
			{
				string? ai = await CallGeminiSummaryAsync(geminiKey, transcript, outLang, ct).ConfigureAwait(false);
				if (!string.IsNullOrWhiteSpace(ai)) return (ai.Trim(), true);
			}
			catch { }
		}

		return (BuildLocalBrief(rows, cfg.UiLanguage), false);
	}

	private static async Task<string?> CallGroqSummaryAsync(string key, string transcript, string outLang, CancellationToken ct)
	{
		using HttpClient http = new(TranslatorService.CreateFastIpv4Handler()) { Timeout = TimeSpan.FromSeconds(12) };
		var payload = new
		{
			model = "llama-3.1-8b-instant",
			temperature = 0.2,
			max_tokens = 450,
			messages = new[]
			{
				new { role = "system", content = $"Summarize this live conversation transcript concisely in {outLang}. Output two short sections: Key Points (3-5 bullets) and Action Items / Questions (if any). Plain text bullets, no fluff." },
				new { role = "user", content = transcript }
			}
		};
		using HttpRequestMessage req = new(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions")
		{
			Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
		};
		req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
		using HttpResponseMessage resp = await http.SendAsync(req, ct).ConfigureAwait(false);
		if (!resp.IsSuccessStatusCode) return null;
		using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
		return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
	}

	private static async Task<string?> CallGeminiSummaryAsync(string key, string transcript, string outLang, CancellationToken ct)
	{
		using HttpClient http = new(TranslatorService.CreateFastIpv4Handler()) { Timeout = TimeSpan.FromSeconds(12) };
		string prompt = $"Summarize this live conversation transcript concisely in {outLang}. Output two short sections: Key Points (3-5 bullets) and Action Items / Questions (if any). Plain text bullets, no fluff.\n\n{transcript}";
		var payload = new
		{
			contents = new[] { new { parts = new[] { new { text = prompt } } } },
			generationConfig = new { temperature = 0.2, maxOutputTokens = 450 }
		};
		using HttpRequestMessage req = new(HttpMethod.Post, "https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent")
		{
			Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
		};
		req.Headers.Add("x-goog-api-key", key);
		using HttpResponseMessage resp = await http.SendAsync(req, ct).ConfigureAwait(false);
		if (!resp.IsSuccessStatusCode) return null;
		using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
		if (!doc.RootElement.TryGetProperty("candidates", out JsonElement cands) || cands.GetArrayLength() == 0) return null;
		return cands[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString();
	}
}
