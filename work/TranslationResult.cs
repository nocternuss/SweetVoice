namespace CanliCeviri;

public sealed record TranslationResult(string TranslatedText, string DetectedLang, bool Success, int ElapsedMs);
