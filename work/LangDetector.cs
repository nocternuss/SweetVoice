using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CanliCeviri;

/// <summary>
/// Ultra-fast (&lt;0.1ms) zero-dependency statistical spoken language classifier.
/// Combines Unicode script detection, 11-language stopword dictionaries, diacritic/contraction
/// heuristics, character 3-gram/4-gram frequency profiles, and Deepgram per-word hints.
/// </summary>
public static class LangDetector
{
	private static readonly Regex WordRx = new Regex(@"[\p{L}']+", RegexOptions.Compiled);

	private static readonly string[] LatinLangs = new string[]
	{
		"en", "fr", "de", "es", "it", "pt", "nl", "pl", "tr", "sv", "ro"
	};

	private static readonly Dictionary<string, HashSet<string>> Stopwords = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
	{
		["fr"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"je", "tu", "il", "elle", "on", "nous", "vous", "ils", "elles", "ce", "ca", "ça",
			"c'est", "c'était", "j'ai", "j'suis", "jsuis", "chuis", "t'es", "t'as", "t'sais", "tsais", "tsé", "t'inquiète", "t'inquiete", "t'inquiètes", "tkt", "tqt",
			"qu'il", "qu'elle", "qu'on", "qu'est", "n'est", "n'a", "l'a", "d'un", "d'une", "s'il", "j'arrive", "j'vais", "jvais", "j'veux", "j'peux", "j'sais", "chais", "j'crois", "j'pense", "j'te", "j'me", "j'lui", "j'avoue", "y'a", "p'têtre", "ptet", "c't'un",
			"pas", "plus", "très", "tres", "bien", "mal", "trop", "tout", "tous", "toute", "rien", "peu", "beaucoup",
			"les", "des", "une", "un", "le", "la", "du", "au", "aux", "dans", "avec", "pour", "sur", "sous", "sans", "chez",
			"mais", "donc", "alors", "parce", "que", "qui", "quoi", "où", "quand", "comment", "pourquoi", "combien",
			"oui", "ouais", "ouep", "mouais", "non", "nan", "bah", "ben", "bof", "bon", "allez", "vas-y", "vazi", "vas", "attends", "attendez", "viens", "venez",
			"regarde", "regardez", "écoute", "ecoute", "arrête", "arrete", "bouge", "laisse", "prends", "donne", "aide",
			"fais", "fait", "faire", "suis", "est", "sont", "était", "avoir", "être", "aller", "vais", "va", "arrive",
			"peux", "peut", "veux", "veut", "sais", "sait", "vois", "voit", "dis", "dit", "faut", "crois", "pense",
			"mec", "gars", "frère", "frere", "frérot", "frerot", "fréro", "frero", "reuf", "pote", "poto", "meuf", "keuf", "keufs", "teuf", "keum", "daron", "daronne", "reum", "reup",
			"wesh", "wech", "wsh", "wallah", "khoya", "sah", "miskine", "cheh",
			"putain", "p'tain", "merde", "bordel", "ouf", "truc", "chose", "genre", "grave", "vraiment", "sérieux", "serieux", "franchement", "carrément", "vachement", "bref", "voilà", "voila",
			"gauche", "droite", "derrière", "derriere", "devant", "ici", "là", "là-bas", "vite", "maintenant", "suite", "porte",
			"balek", "ballec", "osef", "seum", "carré", "carre", "chelou", "zarbi", "vénère", "venere", "relou", "chanmé", "cimer", "mytho", "claqué", "éclaté", "dinguerie", "cramé", "flemme", "dalle", "kiffe", "kiffer", "galère", "taf", "taffer", "thune", "oseille", "bouffer", "piger", "flipper", "mdr", "ptdr", "jpp", "jsp", "hein", "euh",
			"tabarnak", "tabarnac", "ostie", "osti", "calisse", "câlisse", "faque", "icitte", "pantoute", "astheure", "tiguidou", "frette", "septante", "huitante", "nonante",
			"mon", "ma", "mes", "ton", "ta", "tes", "son", "sa", "ses", "notre", "votre", "leur",
			"bonjour", "bonsoir", "salut", "coucou", "merci", "pardon", "désolé", "desole", "quelqu'un", "personne",
			"toujours", "jamais", "encore", "déjà", "deja", "après", "apres", "avant", "pendant", "aussi", "temps", "moment", "place"
		},
		["en"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"the", "is", "are", "was", "were", "be", "been", "being", "am", "have", "has", "had",
			"do", "does", "did", "will", "would", "could", "should", "can", "may", "might", "must",
			"i", "you", "he", "she", "it", "we", "they", "me", "him", "her", "us", "them",
			"my", "your", "his", "its", "our", "their", "this", "that", "these", "those",
			"i'm", "you're", "he's", "she's", "it's", "we're", "they're", "don't", "doesn't", "didn't",
			"can't", "won't", "wouldn't", "isn't", "aren't", "wasn't", "weren't", "haven't", "hasn't",
			"i've", "you've", "we've", "they've", "i'll", "you'll", "he'll", "we'll", "let's", "that's", "what's", "there's",
			"gonna", "wanna", "gotta", "kinda", "sorta", "outta", "lemme", "gimme", "dunno", "ain't", "y'all", "ya'll",
			"imma", "i'mma", "finna", "tryna", "boutta", "coulda", "shoulda", "woulda", "musta", "whatcha", "gotcha", "betcha", "wassup", "prolly", "cuz", "tho", "thru",
			"innit", "bruv", "blud", "fam", "mandem", "gyaldem", "wagwan", "peng", "leng", "wasteman", "vexed", "knackered", "chuffed", "gutted", "gobsmacked", "dodgy", "skint", "bloody", "blimey", "bollocks", "banter", "cheers", "mate", "bloke", "lad", "lass", "reckon",
			"deadass", "lowkey", "highkey", "bussin", "capping", "tripping", "trippin", "buggin", "wildin", "yapping", "cooked", "cracked", "salty", "ghosted", "ngl", "tbh", "idk", "imo", "smh",
			"arvo", "brekkie", "heaps", "strewth", "crikey", "dinnae", "cannae", "isnae", "didnae", "aye", "wee", "craic", "feck",
			"and", "but", "or", "if", "because", "so", "than", "then", "when", "where", "what", "who", "why", "how",
			"on", "at", "to", "for", "with", "from", "by", "about", "into", "over", "after", "before", "behind",
			"not", "yes", "yeah", "yep", "nah", "hey", "bro", "dude", "man", "guys", "wait", "watch", "look",
			"come", "coming", "go", "going", "get", "got", "take", "make", "know", "think", "see", "want", "need",
			"right", "left", "now", "here", "there", "out", "up", "down", "just", "only", "really", "actually",
			"help", "stop", "run", "push", "peek", "heal", "shot", "dead", "kill", "round", "game", "player", "players",
			"please", "thanks", "sorry", "hello", "someone", "everyone", "nothing", "something", "around", "through"
		},
		["de"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"ich", "du", "er", "sie", "es", "wir", "ihr", "nicht", "und", "aber", "oder", "das", "der", "die", "den", "dem",
			"ist", "sind", "bin", "bist", "seid", "war", "ein", "eine", "einen", "einem", "haben", "hat", "habe", "hast",
			"mit", "für", "auf", "aus", "von", "zu", "zum", "zur", "bei", "nach", "über", "unter", "durch", "gegen", "ohne",
			"hier", "dort", "jetzt", "gleich", "kurz", "was", "wie", "wo", "wer", "warum", "wann", "weil", "dass", "wenn", "dann",
			"hallo", "geht", "dir", "mir", "mich", "dich", "uns", "euch", "warte", "komme", "kommen", "gehen", "machen",
			"kann", "kannst", "will", "willst", "muss", "musst", "auch", "noch", "schon", "sehr", "gut", "bitte", "danke",
			"ja", "nein", "links", "rechts", "hinter", "vor", "schnell", "hilfe", "mein", "meine", "dein", "deine", "sein",
			"unser", "dieser", "diese", "dieses", "nur", "mal", "halt", "eigentlich", "wirklich", "los", "komm", "pass", "sofort", "gegner", "schau", "achtung"
		},
		["es"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"que", "qué", "está", "esta", "estoy", "estás", "pero", "para", "como", "cómo", "aquí", "aqui", "allí", "muy",
			"por", "con", "los", "las", "una", "uno", "esto", "eso", "todo", "nada", "ahora", "vamos", "espera", "hola",
			"gracias", "favor", "sí", "yo", "tú", "él", "ella", "nosotros", "ellos", "tengo", "tienes", "tiene", "voy", "vas",
			"viene", "vienen", "izquierda", "derecha", "detrás", "rápido", "ayuda", "cuidado", "mira", "escucha", "amigo",
			"hermano", "porque", "cuando", "donde", "quien", "del", "al", "el", "bien", "alguien", "puerta", "esquina", "vale", "bueno", "oye", "nunca", "siempre", "también"
		},
		["it"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"io", "tu", "lui", "lei", "noi", "voi", "loro", "che", "chi", "cosa", "come", "dove", "quando", "perché", "perche",
			"non", "sì", "sono", "sei", "siamo", "siete", "è", "era", "ho", "hai", "ha", "abbiamo", "hanno",
			"il", "lo", "la", "gli", "le", "un", "una", "uno", "del", "della", "dei", "degli", "delle", "nel", "nella",
			"con", "per", "tra", "fra", "sul", "sulla", "questo", "questa", "quello", "quella", "qui", "qua", "lì",
			"aspetta", "guarda", "ascolta", "vieni", "andiamo", "aiuto", "attento", "attenzione", "sinistra", "destra", "dietro",
			"subito", "adesso", "ora", "veloce", "ciao", "grazie", "prego", "scusa", "amico", "fratello", "bene", "molto", "tutto", "niente", "qualcuno", "porta", "c'è", "allora", "quindi", "anche", "solo"
		},
		["pt"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"eu", "tu", "você", "voce", "ele", "ela", "nós", "nos", "eles", "elas", "que", "quem", "como", "onde", "quando", "porque",
			"não", "nao", "sim", "sou", "és", "é", "somos", "são", "sao", "estou", "está", "esta", "estamos", "estão", "estao",
			"tenho", "tem", "temos", "vou", "vai", "vamos", "os", "as", "um", "uma", "uns", "umas", "do", "da", "dos", "das", "no", "na", "nos", "nas",
			"com", "para", "por", "sem", "sobre", "entre", "isso", "isto", "aquilo", "aqui", "ali", "agora", "muito", "mais", "tudo", "nada",
			"espera", "olha", "escuta", "vem", "cuidado", "ajuda", "esquerda", "direita", "atrás", "atras", "rápido", "rapido",
			"olá", "ola", "oi", "obrigado", "obrigada", "desculpa", "amigo", "mano", "cara", "beleza", "alguém", "alguem", "porta", "também", "tambem", "mas", "então", "entao"
		},
		["nl"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"ik", "jij", "je", "hij", "zij", "ze", "wij", "we", "jullie", "het", "de", "een", "van", "en", "in", "op", "te", "met",
			"voor", "aan", "uit", "door", "naar", "over", "onder", "achter", "bij", "maar", "want", "omdat", "als", "dan", "toen",
			"niet", "geen", "wel", "ja", "nee", "ben", "bent", "is", "zijn", "was", "waren", "heb", "hebt", "heeft", "hebben",
			"kan", "kunt", "kunnen", "wil", "wilt", "willen", "moet", "moeten", "ga", "gaat", "gaan", "kom", "komt", "komen",
			"wacht", "kijk", "luister", "pas", "help", "links", "rechts", "hier", "daar", "nu", "snel", "even", "goed", "heel", "erg",
			"hallo", "hoi", "dank", "bedankt", "sorry", "alsjeblieft", "iemand", "niemand", "alles", "niets", "deur", "vriend", "ook", "nog", "al", "wat", "wie", "waar", "waarom", "hoe"
		},
		["pl"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"ja", "ty", "on", "ona", "ono", "my", "wy", "oni", "one", "to", "ten", "ta", "te", "tam", "tu", "tutaj", "teraz",
			"nie", "tak", "jest", "są", "sa", "jestem", "jesteś", "jestes", "był", "byl", "była", "byla", "mam", "masz", "ma", "mamy", "mają",
			"i", "oraz", "ale", "albo", "lub", "bo", "ponieważ", "że", "ze", "czy", "co", "kto", "gdzie", "kiedy", "jak", "dlaczego",
			"w", "na", "z", "do", "od", "po", "za", "przed", "pod", "nad", "przez", "bez", "dla", "przy", "o", "u",
			"czekaj", "poczekaj", "patrz", "uważaj", "uwazaj", "pomocy", "pomóż", "chodź", "idź", "lewo", "prawo", "szybko",
			"cześć", "czesc", "hej", "dzięki", "dzieki", "proszę", "prosze", "przepraszam", "dobrze", "bardzo", "wszystko", "nic", "ktoś", "ktos", "drzwi", "zaraz", "już", "juz", "jeszcze", "tylko"
		},
		["tr"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"ben", "sen", "biz", "siz", "onlar", "bir", "ve", "ama", "fakat", "için", "ile", "bu", "şu", "o",
			"ne", "neden", "nasıl", "nerede", "kim", "evet", "hayır", "tamam", "bekle", "gel", "git", "bak", "dur",
			"dikkat", "sol", "sağ", "arkanda", "arkandan", "hemen", "şimdi", "burada", "orada", "var", "yok", "değil", "çok", "daha",
			"biraz", "geliyorum", "gidiyorum", "yardım", "kapı", "kapıyı", "kardeşim", "kanka", "lütfen", "teşekkür", "merhaba", "selam", "hızlı", "çabuk", "kimse", "biri", "herkes", "hiç"
		},
		["sv"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"jag", "du", "han", "hon", "den", "det", "vi", "ni", "de", "och", "men", "eller", "att", "som", "för", "med",
			"på", "av", "till", "från", "inte", "är", "var", "har", "hade", "kan", "ska", "vill", "måste", "kom", "kommer",
			"vänta", "titta", "kolla", "lyssna", "hjälp", "vänster", "höger", "bakom", "här", "där", "nu", "snabbt", "hej", "tack", "snälla", "någon", "ingen", "allt", "inget", "bra", "mycket", "också", "bara"
		},
		["ro"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"eu", "tu", "el", "ea", "noi", "voi", "ei", "ele", "și", "si", "dar", "sau", "că", "ca", "care", "ce", "cine", "unde", "când", "cand", "cum", "pentru", "cu", "din", "la", "pe", "în", "in", "de",
			"nu", "da", "sunt", "ești", "esti", "este", "am", "ai", "are", "avem", "au", "pot", "poate", "vreau", "vrea", "vino", "mergem",
			"așteaptă", "asteapta", "uită-te", "atenție", "atentie", "ajutor", "stânga", "dreapta", "spate", "aici", "acolo", "acum", "repede", "salut", "bună", "mulțumesc", "scuze", "cineva", "nimeni", "tot", "nimic", "foarte", "bine", "ușă"
		}
	};

	// Distinctive character 3-gram & 4-gram frequency markers per Latin-script language.
	// Underscore '_' denotes word boundary.
	private static readonly Dictionary<string, string[]> Ngrams = new Dictionary<string, string[]>(StringComparer.Ordinal)
	{
		["en"] = new[]
		{
			"_th", "the", "he_", "ing", "ng_", "and", "nd_", "ion", "tio", "_to", "to_", "_of", "of_", "you", "hat", "tha",
			"ent", "her", "ere", "his", "_in", "in_", "for", "igh", "ght", "oul", "uld", "wit", "ith", "whi", "whe", "wha",
			"n't", "'re", "'ve", "out", "all", "ove", "ver", "est"
		},
		["fr"] = new[]
		{
			"ent", "nt_", "les", "es_", "que", "ue_", "_de", "de_", "ion", "ons", "ns_", "ait", "it_", "est", "st_", "ous",
			"our", "pas", "as_", "des", "une", "ne_", "pou", "dan", "ans", "ave", "vec", "c'e", "j'a", "qu'", "l'a", "d'u",
			"eur", "eau", "aux", "che", "qui", "tre", "ère", "ien"
		},
		["de"] = new[]
		{
			"ich", "ch_", "sch", "ein", "der", "er_", "die", "ie_", "und", "nd_", "den", "en_", "cht", "gen", "ung", "ng_",
			"che", "ver", "ber", "auf", "aus", "mit", "ist", "st_", "das", "nic", "ach", "hei", "kei", "ier", "tz_", "tze",
			"für", "übe", "kom", "war", "jet"
		},
		["es"] = new[]
		{
			"que", "ue_", "los", "os_", "las", "as_", "ión", "ado", "do_", "est", "sta", "ent", "nte", "par", "ara", "con",
			"on_", "por", "or_", "del", "el_", "una", "na_", "ien", "ero", "tra", "aci", "cio", "mos", "es_", "muy", "qui",
			"uid", "dad", "eño", "aña", "ñor"
		},
		["it"] = new[]
		{
			"che", "he_", "ell", "lla", "llo", "gli", "li_", "ion", "zio", "one", "ne_", "per", "con", "non", "on_", "ent",
			"nto", "ato", "to_", "are", "re_", "ere", "ire", "sta", "tto", "tta", "chi", "cco", "zza", "zzo", "amo", "iam",
			"qua", "ues", "all", "del", "erò", "osì", "più"
		},
		["pt"] = new[]
		{
			"que", "ue_", "ção", "ão_", "ões", "ent", "nte", "ado", "do_", "est", "sta", "com", "om_", "par", "ara", "dos",
			"das", "uma", "ma_", "não", "nao", "nha", "nho", "lha", "lho", "mos", "os_", "por", "ais", "em_", "ito", "uit",
			"ess", "iss", "voc", "tem", "vai"
		},
		["nl"] = new[]
		{
			"een", "en_", "van", "an_", "het", "et_", "eer", "ver", "oor", "aar", "ijk", "jk_", "sch", "cht", "ing", "ng_",
			"iet", "nie", "ook", "aan", "uit", "met", "zij", "ijn", "heb", "kan", "maa", "dat", "wat", "goe", "hij", "wij",
			"oei", "eui", "ouw", "eeu"
		},
		["pl"] = new[]
		{
			"nie", "ie_", "prz", "rze", "cze", "sze", "cie", "się", "sie", "jest", "est", "ego", "go_", "ych", "ch_", "owi",
			"ani", "eni", "ość", "osc", "czy", "szy", "rzy", "trz", "dzi", "dzy", "kie", "ski", "cka", "jak", "tak",
			"bar", "ard", "wsz", "kto", "gdz"
		},
		["tr"] = new[]
		{
			"lar", "ler", "ar_", "er_", "bir", "ir_", "yor", "iyo", "uyo", "üyo", "ini", "ını", "dan", "den", "tan", "ten",
			"dir", "dır", "tir", "tır", "mak", "mek", "cak", "cek", "sin", "sın", "sun", "sün", "luk", "lük", "lik", "lık",
			"ama", "için", "iği", "ığı", "çok", "değ", "şim", "ark"
		},
		["sv"] = new[]
		{
			"och", "ch_", "att", "tt_", "det", "et_", "för", "med", "som", "ing", "ng_", "ade", "de_", "nde", "ska", "int",
			"nte", "jag", "ag_", "har", "kan", "kom", "omm", "dig", "mig", "sig", "lig", "het", "isk", "ell", "lle", "var",
			"här", "där", "någ", "vän", "hög"
		},
		["ro"] = new[]
		{
			"are", "re_", "ent", "nte", "ului", "lui", "lor", "or_", "est", "ste", "unt", "nt_", "pen", "tru", "car", "din",
			"in_", "sau", "dar", "cân", "ând", "eat", "eaz", "ion", "țiu", "esc", "sc_", "ate", "te_", "ă_", "ăș", "șt",
			"foa", "art", "bin", "rep"
		}
	};

	// Fast lookup index: ngram -> list of language indices (0..10)
	private static readonly Dictionary<string, List<int>> NgramIndex = BuildNgramIndex();

	// Smoothed log odds from the vocabulary and short conversational examples.
	// Keep this evidence secondary to script, word and acoustic observations.
	private static readonly Dictionary<string,double[]> Profiles=BuildProfiles();
	private static Dictionary<string,double[]> BuildProfiles()
	{
		string[] phrases = {
			"hello please come over here can you hear me wait where are we going watch out behind you thanks",
			"bonjour salut attends regarde je suis derrière toi tu peux venir ici merci beaucoup comment ça va",
			"hallo warte schau mal komm bitte hierher kannst du mich hören vielen dank hinter dir",
			"hola espera mira ven aquí puedes escucharme muchas gracias detrás de ti vamos juntos",
			"ciao aspetta guarda vieni qui puoi sentirmi grazie mille dietro di te andiamo insieme",
			"olá espera olha venha aqui você consegue me ouvir muito obrigado atrás de você",
			"hallo wacht even kijk kom hier kun je mij horen dank je wel achter jou",
			"cześć poczekaj spójrz chodź tutaj czy mnie słyszysz dziękuję bardzo za tobą",
			"merhaba bekle bak buraya gel beni duyabiliyor musun teşekkür ederim arkanda görüşürüz",
			"hej vänta titta kom hit kan du höra mig tack så mycket bakom dig",
			"bună așteaptă uite vino aici mă auzi mulțumesc foarte mult în spatele tău"
		};
		var map=new Dictionary<string,double[]>(StringComparer.Ordinal);
		for(int i=0;i<LatinLangs.Length;i++)
		{
			string seed=BuildPaddedNgramText(string.Join(" ",Stopwords[LatinLangs[i]])+" "+phrases[i]);
			for(int n=3;n<=4;n++)
				for(int j=0;j<=seed.Length-n;j++)
				{
					string gram=seed.Substring(j,n);
					if(!map.TryGetValue(gram,out var v)) map[gram]=v=new double[LatinLangs.Length];
					v[i]++;
				}
		}
		foreach(var v in map.Values)
		{
			double sum=0;
			foreach(double x in v) sum+=x;
			for(int i=0;i<v.Length;i++) v[i]=Math.Log((v[i]+.5)/(sum/v.Length+.5));
		}
		return map;
	}

	private static Dictionary<string, List<int>> BuildNgramIndex()
	{
		var idx = new Dictionary<string, List<int>>(StringComparer.Ordinal);
		for (int i = 0; i < LatinLangs.Length; i++)
		{
			string lang = LatinLangs[i];
			if (!Ngrams.TryGetValue(lang, out string[]? grams)) continue;
			var seenForLang = new HashSet<string>(StringComparer.Ordinal);
			foreach (string g in grams)
			{
				if (!seenForLang.Add(g)) continue;
				if (!idx.TryGetValue(g, out List<int>? list))
				{
					list = new List<int>(2);
					idx[g] = list;
				}
				list.Add(i);
			}
		}
		return idx;
	}

	public static string Detect(string text, string cfgSourceIso, string? deepgramHint, string targetIso, double deepgramConfidence = 0.85)
	{
		string cfg = (cfgSourceIso ?? "auto").Trim().ToLowerInvariant();
		if(cfg=="enfr-fast") cfg="en+fr";
		string dg = NormalizeTwo(deepgramHint);

		// Explicit single source language (e.g. "fr", "en", "de", "es", "ru", "pl", "tr", "ar", etc.):
		// STRICTLY lock to the chosen language so zero cross-language drift can occur.
		if (cfg != "auto" && cfg != "en+fr" && cfg != "multi")
		{
			return NormalizeTwo(cfg);
		}

		if (string.IsNullOrWhiteSpace(text))
		{
			return cfg == "en+fr" ? (dg == "fr" ? "fr" : "en") : (dg.Length == 2 ? dg : "auto");
		}

		string normalized = text.Replace('\u2019', '\'').Replace('\u2018', '\'').Trim();

		// 1. Non-Latin scripts (100% deterministic in Auto/multi mode)
		if (cfg == "auto" || cfg == "multi")
		{
			int cyrillic = 0, arabic = 0, devanagari = 0, kana = 0, hangul = 0, greek = 0, cjk = 0, trSpec = 0, latin = 0;
			foreach (char c in normalized)
			{
				if (c >= '\u0400' && c <= '\u04FF') cyrillic++;
				else if (c >= '\u0600' && c <= '\u06FF') arabic++;
				else if (c >= '\u0900' && c <= '\u097F') devanagari++;
				else if ((c >= '\u3040' && c <= '\u30FF') || (c >= '\u31F0' && c <= '\u31FF')) kana++;
				else if (c >= '\uAC00' && c <= '\uD7AF') hangul++;
				else if (c >= '\u0370' && c <= '\u03FF') greek++;
				else if (c >= '\u4E00' && c <= '\u9FFF') cjk++;
				else if (c == 'ğ' || c == 'Ğ' || c == 'ş' || c == 'Ş' || c == 'ı' || c == 'İ') { trSpec++; latin++; }
				else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F')) latin++;
			}

			if (cyrillic >= 2 && cyrillic >= latin) return dg is "uk" or "bg" or "sr" or "be" or "mk" or "kk" ? dg : "ru";
			if (arabic >= 2 && arabic >= latin) return dg is "fa" or "ur" or "ps" ? dg : "ar";
			if (devanagari >= 2 && devanagari >= latin) return dg is "mr" or "ne" ? dg : "hi";
			if (kana >= 1) return "ja";
			if (hangul >= 1) return "ko";
			if (greek >= 2 && greek >= latin) return "el";
			if (cjk >= 2 && latin < 3) return dg == "ja" ? "ja" : "zh";
			if (trSpec >= 2) return "tr";
			if (latin >= 2 && dg is "ar" or "ru" or "hi" or "ja" or "ko" or "zh" or "el") dg = "";
		}

		// 2. Score all Latin-script languages using diacritics + stopwords + 3/4-gram profiles + Deepgram hint
		double[] scores = new double[LatinLangs.Length];

		// Diacritics (strong language-specific discriminators)
		foreach (char c in normalized)
		{
			switch (c)
			{
				case 'é': case 'è': case 'ê': case 'à': case 'ù': case 'ô': case 'î': case 'œ': case 'É': case 'È': case 'À':
					scores[1] += (c == 'ù' || c == 'è') ? 2.2 : 3.2; // fr
					if (c == 'à' || c == 'è' || c == 'é' || c == 'ù' || c == 'È') scores[4] += 1.9; // it
					break;
				case 'ò': case 'ì': case 'Ò': case 'Ì':
					scores[4] += 4.8; // it (distinctive Italian grave accents)
					break;
				case 'ç': case 'Ç':
					scores[1] += 2.4; // fr
					scores[5] += 2.0; // pt
					scores[8] += 2.2; // tr
					break;
				case 'ß':
					scores[2] += 6.0; // de
					break;
				case 'ä': case 'ö': case 'ü': case 'Ä': case 'Ö': case 'Ü':
					scores[2] += 2.8; // de
					if (c == 'ö' || c == 'ü' || c == 'Ö' || c == 'Ü') scores[8] += 2.4; // tr
					if (c == 'ä' || c == 'ö' || c == 'Ä' || c == 'Ö') scores[9] += 2.2; // sv
					break;
				case 'å': case 'Å':
					scores[9] += 5.5; // sv
					break;
				case 'ñ': case 'Ñ': case '¿': case '¡':
					scores[3] += 5.5; // es
					break;
				case 'á': case 'í': case 'ó': case 'ú':
					scores[3] += 1.8; // es
					scores[5] += 1.5; // pt
					break;
				case 'ã': case 'õ': case 'Ã': case 'Õ':
					scores[5] += 5.5; // pt
					break;
				case 'ł': case 'Ł': case 'ą': case 'ę': case 'ś': case 'ć': case 'ź': case 'ż': case 'ń':
					scores[7] += 5.5; // pl
					break;
				case 'ğ': case 'Ğ': case 'ş': case 'Ş': case 'ı': case 'İ':
					scores[8] += 5.5; // tr
					break;
				case 'ă': case 'Ă': case 'ș': case 'Ș': case 'ț': case 'Ț':
					scores[10] += 5.5; // ro
					break;
			}
		}

		// Stopwords & contractions
		int wordCount = 0;
		foreach (Match m in WordRx.Matches(normalized))
		{
			wordCount++;
			string w = m.Value;
			bool hasApostrophe = w.IndexOf('\'') > 0;

			if (cfg == "en+fr")
			{
				if (Stopwords["en"].Contains(w)) scores[0] += hasApostrophe ? 4.2 : 2.6;
				if (Stopwords["fr"].Contains(w)) scores[1] += hasApostrophe ? 4.2 : 2.6;
			}
			else
			{
				for (int i = 0; i < LatinLangs.Length; i++)
				{
					if (Stopwords[LatinLangs[i]].Contains(w))
					{
						scores[i] += hasApostrophe ? 3.8 : 2.5;
					}
				}
			}
		}

		// Character 3-gram & 4-gram scoring (strip punctuation to '_' so word-boundary grams match cleanly)
		string padded = BuildPaddedNgramText(normalized);
		int gramCount = 0;
		double[] gramHits = new double[LatinLangs.Length];
		for (int i = 0; i <= padded.Length - 3; i++)
		{
			string g3 = padded.Substring(i, 3);
			if (Profiles.TryGetValue(g3,out var profile3))
				for(int j=0;j<profile3.Length;j++) gramHits[j]+=.13*profile3[j];
			if (NgramIndex.TryGetValue(g3, out List<int>? langs3))
			{
				gramCount++;
				double w3 = langs3.Count == 1 ? 1.0 : (0.7 / langs3.Count);
				foreach (int li in langs3) gramHits[li] += w3;
			}
			if (i <= padded.Length - 4)
			{
				string g4 = padded.Substring(i, 4);
				if (Profiles.TryGetValue(g4,out var profile4))
					for(int j=0;j<profile4.Length;j++) gramHits[j]+=.16*profile4[j];
				if (NgramIndex.TryGetValue(g4, out List<int>? langs4))
				{
					double w4 = langs4.Count == 1 ? 1.3 : (0.9 / langs4.Count);
					foreach (int li in langs4) gramHits[li] += w4;
				}
			}
		}

		double gramScale = gramCount > 0 ? Math.Min(1.2, 6.0 / Math.Max(4, gramCount)) : 0.0;
		for (int i = 0; i < LatinLangs.Length; i++)
		{
			scores[i] += gramHits[i] * 0.85 * gramScale;
		}

		// Weighted Deepgram per-word majority hint
		if (dg.Length == 2)
		{
			int dgIdx = Array.IndexOf(LatinLangs, dg);
			if (dgIdx >= 0)
			{
				// Stronger prior when Deepgram is confident and text is short (<4 words)
				double hintWeight = wordCount <= 3
					? (deepgramConfidence >= 0.80 ? 2.6 : 1.5)
					: (deepgramConfidence >= 0.80 ? 1.8 : 1.0);
				scores[dgIdx] += hintWeight;
			}
		}

		// Dedicated EN + FR mode: strictly resolve between English (0) and French (1)
		if (cfg == "en+fr")
		{
			if (scores[1] > scores[0] + 0.15) return "fr";
			if (scores[0] > scores[1] + 0.15) return "en";
			return dg == "fr" ? "fr" : "en";
		}

		// Full Auto mode: pick clear statistical winner
		int bestIdx = 0;
		double bestScore = -1.0;
		double secondScore = -1.0;
		for (int i = 0; i < scores.Length; i++)
		{
			if (scores[i] > bestScore)
			{
				secondScore = bestScore;
				bestScore = scores[i];
				bestIdx = i;
			}
			else if (scores[i] > secondScore)
			{
				secondScore = scores[i];
			}
		}

		if (bestScore >= 2.2 && bestScore > secondScore + 0.6)
		{
			return LatinLangs[bestIdx];
		}

		if (dg.Length == 2)
		{
			return dg;
		}

		if (bestScore >= 1.8 && bestScore > secondScore)
		{
			return LatinLangs[bestIdx];
		}

		return "auto";
	}

	/// <summary>
	/// Scores a dual-stream Deepgram candidate ("fr" or "en") by fusing per-word acoustic confidence
	/// (mean + median + alt), stopword density, diacritics, apostrophe contractions, FR/EN character
	/// trigram log-likelihood, and per-speaker hysteresis stickiness.
	/// </summary>
	public static double ScoreDualCandidate(
		string text,
		double altConfidence,
		double meanWordConfidence,
		double medianWordConfidence,
		string expectLang,
		string? speakerPreferredLang = null)
	{
		if (string.IsNullOrWhiteSpace(text)) return -100.0;

		string normalized = text.Replace('\u2019', '\'').Replace('\u2018', '\'').Trim();
		int frHits = 0, enHits = 0, frAccent = 0, frContr = 0, enContr = 0, wordCount = 0;

		foreach (char c in normalized)
		{
			if (c == 'é' || c == 'è' || c == 'ê' || c == 'à' || c == 'ù' || c == 'ç' || c == 'ô' || c == 'î' || c == 'œ' || c == 'É' || c == 'È' || c == 'À')
				frAccent++;
		}

		var frSet = Stopwords["fr"];
		var enSet = Stopwords["en"];

		foreach (Match m in WordRx.Matches(normalized))
		{
			wordCount++;
			string w = m.Value;
			bool hasApos = w.IndexOf('\'') > 0;
			bool isFr = frSet.Contains(w);
			bool isEn = enSet.Contains(w);
			if (isFr)
			{
				frHits++;
				if (hasApos) frContr++;
			}
			if (isEn)
			{
				enHits++;
				if (hasApos) enContr++;
			}
		}

		// Character trigram log-likelihood ratio for FR vs EN
		string padded = BuildPaddedNgramText(normalized);
		double frTri = 0.0, enTri = 0.0;
		for (int i = 0; i <= padded.Length - 3; i++)
		{
			string g = padded.Substring(i, 3);
			if (Profiles.TryGetValue(g,out var odds)) {frTri+=.28*odds[1]; enTri+=.28*odds[0];}
			if (NgramIndex.TryGetValue(g, out List<int>? langs))
			{
				bool hasEn = langs.Contains(0);
				bool hasFr = langs.Contains(1);
				if (hasFr && !hasEn) frTri += 1.0;
				else if (hasEn && !hasFr) enTri += 1.0;
			}
		}
		double triNorm = wordCount > 0 ? Math.Min(1.5, 4.0 / Math.Max(2, wordCount)) : 1.0;
		double triDiff = (frTri - enTri) * 0.55 * triNorm;

		// Fused acoustic confidence (mean + median word confidence strongly penalizes wrong-language gibberish!)
		double effMean = meanWordConfidence > 0.0 ? meanWordConfidence : altConfidence;
		double effMed = medianWordConfidence > 0.0 ? medianWordConfidence : effMean;
		double fusedConf = Math.Clamp(0.45 * effMean + 0.35 * effMed + 0.20 * altConfidence, 0.0, 1.0);
		double confScore = fusedConf * 12.0;

		double densityScale = wordCount > 0 ? Math.Min(1.6, 4.5 / Math.Max(2, wordCount)) : 1.0;
		double stickiness = (!string.IsNullOrEmpty(speakerPreferredLang) && speakerPreferredLang == expectLang) ? 1.5 : 0.0;

		if (expectLang == "fr")
		{
			return confScore
			       + (frHits * 2.3 * densityScale)
			       + (frContr * 2.2)
			       + (frAccent * 2.6)
			       + triDiff
			       - (enHits * 1.6 * densityScale)
			       - (enContr * 2.0)
			       + stickiness;
		}
		return confScore
		       + (enHits * 2.3 * densityScale)
		       + (enContr * 2.2)
		       - triDiff
		       - (frHits * 1.6 * densityScale)
		       - (frContr * 2.0)
		       - (frAccent * 3.2)
		       + stickiness;
	}

	public static double ScoreDualCandidate(string text, double confidence, string expectLang)
		=> ScoreDualCandidate(text, confidence, confidence, confidence, expectLang, null);

	private static readonly HashSet<string> ValidShortReplies = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"ok", "okay", "yup", "yep", "nope", "nah", "yeah", "nice", "cool", "good", "great", "fine", "sure", "true", "false", "wow", "oops",
		"hello", "hi", "hey", "yo", "bye", "thanks", "cheers", "sorry", "please", "wait", "stop", "go", "run", "help", "push", "peek",
		"clear", "mid", "short", "long", "plant", "defuse", "contact", "enemy", "reloading", "gg", "ez", "bro", "dude", "mate", "bruv", "fam",
		"bet", "cap", "facts", "word", "same", "valid", "chill", "safe", "calm", "innit", "wagwan", "deadass", "lowkey", "sus", "cooked", "aye", "grand", "sound", "seriously", "honestly", "exactly", "literally", "maybe", "never", "always",
		"d'accord", "parfait", "super", "exact", "exactement", "salut", "coucou", "bonjour", "bonsoir", "merci", "cimer", "pardon", "bravo",
		"ouais", "ouep", "oui", "non", "nan", "vas-y", "vazi", "allez", "attends", "arrête", "viens", "regarde", "écoute", "bizarre", "chelou", "grave",
		"wesh", "carré", "balek", "osef", "cheh", "ouf", "vénère", "relou", "flemme", "wallah", "sah", "frérot", "fréro", "mec", "meuf", "putain", "merde", "mdr", "ptdr", "tkt", "jpp", "jsp", "quoi", "hein", "voilà", "bref", "jamais", "toujours"
	};

	public static bool IsKnownNativeShort(string text, string lang)
	{
		if (string.IsNullOrWhiteSpace(text)) return false;
		string clean = text.Replace('\u2019', '\'').Replace('\u2018', '\'').Trim().Trim('.', ',', '!', '?', ';', ':');
		if (clean.Length == 0 || clean.Contains(' ')) return false;
		if (ValidShortReplies.Contains(clean)) return true;
		return !string.IsNullOrEmpty(lang) && Stopwords.TryGetValue(lang, out var set) && set.Contains(clean);
	}

	private static string BuildPaddedNgramText(string normalized)
	{
		var sb = new System.Text.StringBuilder(normalized.Length + 2);
		sb.Append('_');
		bool prevUnderscore = true;
		foreach (char raw in normalized)
		{
			char c = char.ToLowerInvariant(raw);
			if (char.IsLetter(c) || c == '\'')
			{
				sb.Append(c);
				prevUnderscore = false;
			}
			else if (!prevUnderscore)
			{
				sb.Append('_');
				prevUnderscore = true;
			}
		}
		if (!prevUnderscore) sb.Append('_');
		return sb.ToString();
	}

	/// <summary>
	/// Detects noisy 1-word wrong-language phonetic glitches (e.g. "Figure", "Siguel.", "What child")
	/// before the true language stream has stabilized.
	/// </summary>
	public static bool IsLikelyNoisyGlitch(string text, double meanConf, double medianConf, string expectLang)
	{
		if (string.IsNullOrWhiteSpace(text)) return true;
		string normalized = text.Replace('\u2019', '\'').Replace('\u2018', '\'').Trim();
		string[] words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (words.Length > 2) return false;

		double effConf = medianConf > 0.0 ? Math.Min(meanConf, medianConf) : meanConf;
		if (words.Length == 1)
		{
			// Allow clean native words & common 1-word conversational replies without blocking real speech starts
			string clean = words[0].Trim('.', ',', '!', '?', ';', ':');
			bool knownNative = (Stopwords.TryGetValue(expectLang, out var set) && set.Contains(clean)) || ValidShortReplies.Contains(clean);
			if (knownNative && effConf >= 0.62) return false;
			if (effConf < 0.74) return true;
		}
		else if (words.Length == 2)
		{
			// Suppress only very shaky 2-word phonetic guesses
			if (effConf > 0.0 && effConf < 0.50) return true;
		}
		return false;
	}

	/// <summary>
	/// Guards Auto-Detect (language=multi) against false non-Latin script hallucinations
	/// (e.g. Arabic/Hindi bursts triggered by guttural French R's, coughs, mic pops, or game SFX).
	/// Allows genuine high-confidence multi-word Russian, Arabic, Japanese, Korean, and Hindi speech.
	/// </summary>
	public static bool IsLikelyScriptHallucination(string text, double confidence, double medianWordConf = 0.0)
	{
		if (string.IsNullOrWhiteSpace(text)) return true;

		int arabic = 0, devanagari = 0, cyrillic = 0, cjkKanaHangul = 0, latin = 0;
		foreach (char c in text)
		{
			if (!char.IsLetter(c)) continue;
			if (c >= '\u0600' && c <= '\u06FF') arabic++;
			else if (c >= '\u0900' && c <= '\u097F') devanagari++;
			else if (c >= '\u0400' && c <= '\u04FF') cyrillic++;
			else if ((c >= '\u3040' && c <= '\u9FFF') || (c >= '\uAC00' && c <= '\uD7AF')) cjkKanaHangul++;
			else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F')) latin++;
		}

		int nonLatin = arabic + devanagari + cyrillic + cjkKanaHangul;
		if (nonLatin == 0) return false;

		int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
		double effConf = medianWordConf > 0.0 ? Math.Min(confidence, medianWordConf) : confidence;

		// Reject short mixed-script garbage (e.g. Latin + random Arabic/Devanagari word from noise)
		if (latin >= 2 && (arabic > 0 || devanagari > 0) && words < 5)
		{
			return true;
		}

		// Arabic & Devanagari are the #1 false-positive hallucination targets for French guttural R's & SFX
		if (arabic > 0 || devanagari > 0)
		{
			if (effConf > 0.0 && effConf < 0.84) return true;
			if (words < 2 && (nonLatin < 5 || effConf < 0.92)) return true;
			return false;
		}

		// Cyrillic, Japanese, Korean: genuine speech easily passes >=0.72, while 1-token cough ghosts fail
		if (effConf > 0.0 && effConf < 0.70) return true;
		if (words < 2 && nonLatin < 4 && effConf < 0.86) return true;
		return false;
	}

	private static string NormalizeTwo(string? iso)
	{
		if (string.IsNullOrWhiteSpace(iso)) return "";
		string s = iso.Trim().ToLowerInvariant().Split('-')[0];
		s=s switch {
            "english"=>"en","french"=>"fr","turkish"=>"tr","german"=>"de","russian"=>"ru",
            "ukrainian"=>"uk","arabic"=>"ar","spanish"=>"es","italian"=>"it","japanese"=>"ja",
            "chinese"=>"zh","korean"=>"ko","portuguese"=>"pt","polish"=>"pl","persian"=>"fa",_=>s};
		return s.Length == 2 && char.IsAsciiLetter(s[0]) && char.IsAsciiLetter(s[1]) ? s : "";
	}
}
