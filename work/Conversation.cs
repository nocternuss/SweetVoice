using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace CanliCeviri;

internal static class Conversation
{
    static readonly Regex Joke=new(@"\b(mdr|ptdr|lol|haha+|şaka|şakaydı|kidding|rigole|déconne)\b|😂|🤣", RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Ironic=new(@"\b(yeah right|ouais c'est ça|tabii canım|aynen kesin|bien sûr que oui)\b|🙄", RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Angry=new(@"\b(yeter artık|ferme ta gueule|shut up|arrête ça|kes artık)\b|😡",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static string Tone(string line) =>
        Joke.IsMatch(line) ? "Keep the playful tone." :
        Ironic.IsMatch(line) ? "Preserve possible irony if supported by context." :
        Angry.IsMatch(line) ? "Keep frustration without adding insults." :
        "Preserve tone without adding profanity.";

    internal static string Terms(string raw,string line,string src,string tgt,out string? exact)
    {
        exact=null;
        if(raw.Length==0)return "";
        var terms=new System.Text.StringBuilder();
        foreach(var row in raw.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Take(100))
        {
            int eq=row.IndexOf('=');
            if(eq<1)continue;
            string key=row[..eq].Trim(), value=row[(eq+1)..].Trim();
            if(key.StartsWith('['))
            {
                string prefix=$"[{src}>{tgt}]";
                if(!key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
                key=key[prefix.Length..].Trim();
            }
            if(key.Length==0 || value.Length==0)continue;
            if(line.TrimEnd('.','?','!').Equals(key,StringComparison.OrdinalIgnoreCase))exact=value;
            if(line.Contains(key,StringComparison.OrdinalIgnoreCase) && terms.Length<400)terms.AppendLine($"{key} = {value}");
        }
        return terms.ToString();
    }

    internal static string? Contextual(string line,string src,string tgt,string previous)
    {
        if(previous.Length==0)return null;
        string key=line.Trim().TrimEnd('.','?','!').ToLowerInvariant();
        if(src=="fr" && tgt=="tr" && key=="il est où" && Regex.IsMatch(previous,@"\b(le micro|mon micro|ton micro)\b",RegexOptions.IgnoreCase))return "Mikrofon nerede?";
        if(src=="en" && tgt=="tr" && key=="i got it" && Regex.IsMatch(previous,@"\b(understand|explain|mean)\b",RegexOptions.IgnoreCase))return "Anladım.";
        if(src=="tr" && key=="geliyor" && Regex.IsMatch(previous,@"\b(sesim|mikrofonum)\b",RegexOptions.IgnoreCase))
            return tgt=="fr"?"Je t'entends.":tgt=="en"?"I can hear you.":null;
        return null;
    }

    internal static string Repair(string text,string lang)
    {
        string fixedText=lang switch {
            "tr"=>Regex.Replace(text,@"\b(sesin|sesim)\s+kesili\s*yo(r)?\b","$1 kesiliyor",RegexOptions.IgnoreCase),
            "fr"=>Regex.Replace(text,@"\b(j'ai|t'as|il a) (grave|trop) le somme\b","$1 $2 le seum",RegexOptions.IgnoreCase),
            _=>text
        };
        if(fixedText.Length>480)return fixedText;
        try { return Regex.Replace(fixedText,@"\b([\p{L}']+(?: [\p{L}']+){2,6})(?:[, ]+\1){2,}\b","$1",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(40)); }
        catch(RegexMatchTimeoutException) { return fixedText; }
    }
}
