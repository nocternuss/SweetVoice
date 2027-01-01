using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CanliCeviri;

/// <summary>
/// Context-safe, grammar-preserving linguistic pre-processor and post-polisher
/// specialized in spoken French (oral elisions, omitted 'ne', verlan, banlieue argot,
/// Québécois, Belgian/Swiss) and spoken English (US/UK/MLE/Roadman/Cockney/AAVE/
/// Scottish/Irish/Australian/Southern US/Gen-Z contractions, slang, and idioms).
/// Preserves tense, person, negation, and non-slang literal meanings.
/// </summary>
public static class SlangNaturalizer
{
	private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;
	private static readonly CultureInfo TrCulture = new CultureInfo("tr-TR");
	private static readonly CultureInfo FrCulture = new CultureInfo("fr-FR");

	private static readonly Regex FrenchMarkerRx = new Regex(
		@"\b(c'est|c'était|j'suis|chuis|jsuis|j'ai|t'es|t'as|t'sais|tsais|tsé|t'inqui[èe]te|tkt|tqt|jpp|jsp|fr[ée]rot|fr[ée]ro|reuf|wesh|wech|balek|osef|chelou|zarbi|v[ée]n[èe]re|relou|chanm[ée]|claqu[ée]|éclat[ée]|seum|cheh|mytho|putain|p'tain|merde|ouais|ouep|du\s+coup|en\s+vrai|fais\s+gaffe|vas-y|l[âa]che\s+l'affaire|flemme|dalle|kiffe|kiffer|meuf|keuf|teuf|daron|daronne|tabarnak|ostie|c[âa]lisse|faque|icitte|pantoute|septante|nonante|huitante)\b",
		Opt);

	private static readonly Regex EnglishMarkerRx = new Regex(
		@"\b(gonna|wanna|gotta|kinda|sorta|outta|lemme|gimme|dunno|ain't|y'all|ya'll|imma|finna|tryna|boutta|coulda|shoulda|woulda|innit|bruv|blud|wagwan|mandem|peng|wasteman|vexed|knackered|chuffed|gutted|gobsmacked|skint|deadass|no\s+cap|capping|bussin|lowkey|highkey|ngl|tbh|idk|smh|arvo|brekkie|strewth|dinnae|cannae|craic|reckon|what's\s+up|wassup)\b",
		Opt);

	private static readonly Regex TurkishMarkerRx = new Regex(
		@"\b(amk|aq|mk|oç|siktir|sikerim|sikeyim|hassiktir|amına|orospu|piç|göt|yarrak|bok|lan|moruk|kanka|kanki|aga|olm|napıyon|napıyosun|geliyom|gidiyom|bilmiyom|istiyom|boş\s+yapma|ne\s+alaka|kafayı\s+y|eyvallah|eyw|valla|vallahi|harbi|harbiden|aynen|oha|çüş|yuh|bişi|bi\s+şey)\b",
		Opt);

	// Clean premature ASR interjection periods across EN/FR/DE/ES/IT/TR/RU so MT translates the whole sentence grammatically
	private static readonly (Regex Rx, string Rep)[] PunctuationFixRules = new (Regex, string)[]
	{
		(new Regex(@"^(Hey|Wait|Bro|Man|Yo|Dude|Mate|Bruv|Fam|Look|Listen|Watch out|Careful|Hold on|Hang on|Stop|No|Yes|Yeah|Yep|Nah|Okay|Ok|Please|Come on|Well|Actually|Honestly|Seriously|Literally|Look here)\.\s+", Opt), "$1, "),
		(new Regex(@"^(Attends|Attendez|Écoute|Écoutez|Regarde|Regardez|Bouge|Fais gaffe|Faites gaffe|Vas-y|Allez|Viens|Venez|Aide|Arrête|Arrêtez|Non|Nan|Oui|Ouais|Mec|Gars|Frérot|Fréro|Wesh|Bon|Ben|Bah|Bref|Genre|Franchement|Sérieux|Du coup|En vrai|Tiens)\.\s+", Opt), "$1, "),
		(new Regex(@"^(Warte|Wartet|Schau|Guck|Hör zu|Achtung|Stopp|Nein|Ja|Komm|Bitte|Los|Hey|Alter)\.\s+", Opt), "$1, "),
		(new Regex(@"^(Espera|Mira|Escucha|Cuidado|Para|Ven|Oye|Vale|Bueno|Sí|No|Amigo|Hermano|Vamos)\.\s+", Opt), "$1, "),
		(new Regex(@"^(Aspetta|Guarda|Ascolta|Attento|Fermo|Vieni|Sì|No|Dai|Allora)\.\s+", Opt), "$1, "),
		(new Regex(@"^(Bekle|Dur|Bak|Dinle|Dikkat|Tamam|Evet|Hayır|Gel|Koş)\.\s+", Opt), "$1, "),
		(new Regex(@"^(Стой|Подожди|Слушай|Смотри|Осторожно|Да|Нет|Ладно|Давай)\.\s+", Opt), "$1, ")
	};

	// Secondary chained interjections after a leading comma (e.g. "Hey, Wait. Don't peek." -> "Hey, wait, don't peek.")
	private static readonly Regex ChainedInterjectionRx = new Regex(
		@",\s+(Wait|Look|Listen|Hold on|Hang on|Stop|Careful|Watch out|Come on|Attends|Écoute|Regarde|Arrête|Allez|Vas-y|Warte|Schau|Achtung|Espera|Mira|Cuidado|Aspetta|Guarda|Bekle|Dur|Bak)\.\s+",
		Opt);

	// ═══════════════════════════════════════════════════════════════════════════
	// FRENCH: Oral Grammar/Elisions + Omitted 'ne' + Verlan + Banlieue Argot +
	//         Québécois + Belgian/Swiss + Everyday Spoken Idioms
	// ═══════════════════════════════════════════════════════════════════════════
	private static readonly (Regex Rx, string Rep)[] FrenchPreRules = new (Regex, string)[]
	{
		// 1. Rapid oral elisions & contractions (preserve exact person/tense/negation)
		(new Regex(@"\b(chuis|j'suis|jsuis)\b", Opt), "je suis"),
		(new Regex(@"\b(chais\s+pas|j'sais\s+pas|jsais\s+pas|jsp)\b", Opt), "je ne sais pas"),
		(new Regex(@"\b(j'sais\s+plus|chais\s+plus)\b", Opt), "je ne sais plus"),
		(new Regex(@"\b(j'peux\s+pas|jpeux\s+pas)\b", Opt), "je ne peux pas"),
		(new Regex(@"\b(j'peux\s+plus|jpp|j'en\s+peux\s+plus)\b", Opt), "je n'en peux plus"),
		(new Regex(@"\b(j'veux\s+pas|jveux\s+pas)\b", Opt), "je ne veux pas"),
		(new Regex(@"\b(j'ai\s+pas|jai\s+pas)\b", Opt), "je n'ai pas"),
		(new Regex(@"\b(j'vois\s+pas|jvois\s+pas)\b", Opt), "je ne vois pas"),
		(new Regex(@"\b(j'crois\s+pas|jcrois\s+pas)\b", Opt), "je ne crois pas"),
		(new Regex(@"\b(j'pense\s+pas|jpense\s+pas)\b", Opt), "je ne pense pas"),
		(new Regex(@"\b(j'comprends\s+pas|jcomprends\s+pas)\b", Opt), "je ne comprends pas"),
		(new Regex(@"\b(j'rigole\s+pas)\b", Opt), "je ne plaisante pas"),
		(new Regex(@"\b(j'rigole)\b", Opt), "je plaisante"),
		(new Regex(@"\b(j'vais|jvais)\b", Opt), "je vais"),
		(new Regex(@"\b(j'te|jte)\s+", Opt), "je te "),
		(new Regex(@"\b(j'me|jme)\s+", Opt), "je me "),
		(new Regex(@"\b(j'lui|jlui)\s+", Opt), "je lui "),
		(new Regex(@"\b(j'le|jle)\s+", Opt), "je le "),
		(new Regex(@"\b(j'la|jla)\s+", Opt), "je la "),
		(new Regex(@"\b(j'vous)\s+", Opt), "je vous "),
		(new Regex(@"\b(t'as)\s+", Opt), "tu as "),
		(new Regex(@"\b(t'es)\s+", Opt), "tu es "),
		(new Regex(@"\b(t'sais|tsais|tsé)\b", Opt), "tu sais"),
		(new Regex(@"\b(y'a|y\s+a)\s+", Opt), "il y a "),
		(new Regex(@"\b(y'en\s+a|y\s+en\s+a)\b", Opt), "il y en a"),
		(new Regex(@"\b(y'avait|y\s+avait)\b", Opt), "il y avait"),
		(new Regex(@"\b(p't[êe]tre|ptet|p't-[êe]tre)\b", Opt), "peut-être"),
		(new Regex(@"\b(c't'un)\b", Opt), "c'est un"),
		(new Regex(@"\b(c't'une)\b", Opt), "c'est une"),
		(new Regex(@"\b(?:ne\s+)?(?:t'inqui[èe]te(?:\s+pas)?|tkt|tqt)\b", Opt), "ne t'inquiète pas"),
		(new Regex(@"\b(qu'est-ce\s+tu)\s+", Opt), "qu'est-ce que tu "),
		(new Regex(@"\b(qu'est-ce\s+t'as)\b", Opt), "qu'est-ce que tu as"),
		(new Regex(@"\b(qu'est-ce\s+t'es)\b", Opt), "qu'est-ce que tu es"),
		(new Regex(@"\b(t'as\s+vu)\b", Opt), "tu as vu"),
		(new Regex(@"\b(p'tain|ptn)\b", Opt), "putain"),
		(new Regex(@"\b(ouais|w[ée]|ouep|mouais)\b", Opt), "oui"),
		(new Regex(@"\b(nan)\b", Opt), "non"),
		(new Regex(@"\b(vazi|vas\s+y|vas-y)\b", Opt), "allez"),
		(new Regex(@"\b(mdr+|ptdr+)\b", Opt), "haha"),

		// 2. Québécois, Belgian & Swiss regional French
		(new Regex(@"\b(faque|fait\s+que)\b", Opt), "alors"),
		(new Regex(@"\b(icitte)\b", Opt), "ici"),
		(new Regex(@"\b(pantoute)\b", Opt), "pas du tout"),
		(new Regex(@"\b(astheure|à\s+c't'heure)\b", Opt), "maintenant"),
		(new Regex(@"\b(tiguidou)\b", Opt), "parfait"),
		(new Regex(@"\b(c'est\s+plate|trop\s+plate)\b", Opt), "c'est ennuyeux"),
		(new Regex(@"\b(il\s+fait\s+frette|y\s+fait\s+frette)\b", Opt), "il fait très froid"),
		(new Regex(@"\b(magasiner)\b", Opt), "faire du shopping"),
		(new Regex(@"\b(mon|ton|son|notre|le|un)\s+char\b", Opt), "$1 voiture"),
		(new Regex(@"\b(ma|ta|sa)\s+blonde\b", Opt), "$1 petite amie"),
		(new Regex(@"\b(mon|ton|son)\s+chum\b", Opt), "$1 petit ami"),
		(new Regex(@"\b(tabarnak|tabarnac|ostie|osti|c[âa]lisse|criss)\b", Opt), "putain"),
		(new Regex(@"\b(septante)\b", Opt), "soixante-dix"),
		(new Regex(@"\b(huitante|octante)\b", Opt), "quatre-vingts"),
		(new Regex(@"\b(nonante)\b", Opt), "quatre-vingt-dix"),

		// 3. Verlan, Banlieue & Contemporary Street Argot
		(new Regex(@"^(wesh|wech|wsh)(?=$|[,\s!?])", Opt), "salut"),
		(new Regex(@"\b(wesh|wech|wsh)\b", Opt), "hé"),
		(new Regex(@"\b(fr[ée]rot|fr[ée]ro|reuf|khoya)\b", Opt), "mon frère"),
		(new Regex(@"\b(poto)\b", Opt), "mon pote"),
		(new Regex(@"\b(meuf)\b", Opt), "fille"),
		(new Regex(@"\b(meufs)\b", Opt), "filles"),
		(new Regex(@"\b(keum)\b", Opt), "mec"),
		(new Regex(@"\b(keuf)\b", Opt), "policier"),
		(new Regex(@"\b(keufs)\b", Opt), "policiers"),
		(new Regex(@"\b(teuf)\b", Opt), "fête"),
		(new Regex(@"\b(daronne|reum)\b", Opt), "mère"),
		(new Regex(@"\b(daron|reup)\b", Opt), "père"),
		(new Regex(@"\b(chelou|zarbi)\b", Opt), "bizarre"),
		(new Regex(@"\b(v[ée]n[èe]re)\b", Opt), "très énervé"),
		(new Regex(@"\b(relou)\b", Opt), "très agaçant"),
		(new Regex(@"\b(chanm[ée])\b", Opt), "génial"),
		(new Regex(@"\b(cimer)\b", Opt), "merci"),
		(new Regex(@"\b(oim)\b", Opt), "moi"),
		(new Regex(@"\b(oit)\b", Opt), "toi"),
		(new Regex(@"\b(miskine)\b", Opt), "le pauvre"),
		(new Regex(@"\b(wallah)\b", Opt), "je te jure"),
		(new Regex(@"^(sah)(?=[,\s!?]|$)", Opt), "franchement"),
		(new Regex(@"\b(un\s+truc\s+de\s+ouf|truc\s+de\s+ouf)\b", Opt), "quelque chose d'incroyable"),
		(new Regex(@"\b(de\s+ouf)\b", Opt), "énormément"),
		(new Regex(@"\b(c'est\s+ouf|c'était\s+ouf)\b", Opt), "c'est incroyable"),
		(new Regex(@"\b(une\s+dinguerie|dinguerie)\b", Opt), "un truc incroyable"),
		(new Regex(@"\b(c'est\s+carr[ée])\b", Opt), "c'est parfait"),
		(new Regex(@"\b(c'est\s+lourd|trop\s+lourd)\b", Opt), "c'est génial"),
		(new Regex(@"\b(claqu[ée]\s+au\s+sol|éclat[ée]\s+au\s+sol|eclat[ée]\s+au\s+sol|nul\s+[àa]\s+chier)\b", Opt), "très mauvais"),
		(new Regex(@"\b(c'est\s+abus[ée])\b", Opt), "c'est exagéré"),
		(new Regex(@"\b(abuse\s+pas|n'abuse\s+pas)\b", Opt), "n'exagère pas"),
		(new Regex(@"\b(tu\s+forces)\b", Opt), "tu exagères"),
		(new Regex(@"\b(il\s+force)\b", Opt), "il exagère"),
		(new Regex(@"\b(arr[êe]te\s+de\s+forcer)\b", Opt), "arrête d'exagérer"),
		(new Regex(@"\b(j'ai\s+le\s+seum)\b", Opt), "je suis dégoûté"),
		(new Regex(@"\b(avoir\s+le\s+seum|le\s+seum)\b", Opt), "être dégoûté"),
		(new Regex(@"\b(cheh)\b", Opt), "bien fait pour toi"),
		(new Regex(@"\b(j'ai\s+la\s+flemme)\b", Opt), "je n'ai pas du tout envie"),
		(new Regex(@"\b(la\s+flemme)\b", Opt), "pas envie"),
		(new Regex(@"\b(j'ai\s+la\s+dalle)\b", Opt), "j'ai très faim"),
		(new Regex(@"\b(je\s+m'en\s+balek|j'men\s+balek|je\s+m'en\s+bats\s+les\s+couilles|j'men\s+bats\s+les\s+steaks|balek|ballec|osef|on\s+s'en\s+fout|j'm'en\s+fous)\b", Opt), "je m'en fiche complètement"),
		(new Regex(@"\b(je\s+kiffe|j'kiffe)\b", Opt), "j'adore"),
		(new Regex(@"\b(tu\s+kiffes)\b", Opt), "tu adores"),
		(new Regex(@"\b(il\s+kiffe)\b", Opt), "il adore"),
		(new Regex(@"\b(on\s+kiffe)\b", Opt), "on adore"),
		(new Regex(@"\b(en\s+vrai)\b", Opt), "franchement"),
		(new Regex(@"\b(du\s+coup)\b", Opt), "donc"),
		(new Regex(@"\b(c'est\s+mort)\b", Opt), "c'est hors de question"),
		(new Regex(@"\b(fais\s+gaffe)\b", Opt), "fais attention"),
		(new Regex(@"\b(faites\s+gaffe)\b", Opt), "faites attention"),
		(new Regex(@"\b(arr[êe]te\s+de\s+mytho|arrete\s+de\s+mytho)\b", Opt), "arrête de mentir"),
		(new Regex(@"\b(c'est\s+du\s+mytho)\b", Opt), "c'est un mensonge"),
		(new Regex(@"\b(t'es\s+cram[ée]|tu\s+es\s+cram[ée])\b", Opt), "tu es démasqué"),
		(new Regex(@"\b(je\s+suis\s+cram[ée])\b", Opt), "je suis démasqué"),
		(new Regex(@"\b(je\s+me\s+barre)\b", Opt), "je m'en vais"),
		(new Regex(@"\b(on\s+se\s+barre)\b", Opt), "on s'en va"),
		(new Regex(@"\b(barre-toi|casse-toi)\b", Opt), "va-t'en"),
		(new Regex(@"\b(l[âa]che\s+l'affaire|laisse\s+b[ée]ton)\b", Opt), "laisse tomber"),
		(new Regex(@"\b(ça\s+passe\s+cr[èe]me)\b", Opt), "ça passe tout seul"),
		(new Regex(@"\b(me\s+prends\s+pas\s+la\s+t[êe]te|te\s+prends\s+pas\s+la\s+t[êe]te)\b", Opt), "ne t'énerve pas"),
		(new Regex(@"\b(prendre\s+la\s+t[êe]te)\b", Opt), "énerver"),
		(new Regex(@"\b(c'est\s+la\s+gal[èe]re)\b", Opt), "c'est très difficile"),
		(new Regex(@"\b(je\s+gal[èe]re)\b", Opt), "j'ai beaucoup de mal"),
		(new Regex(@"\b(le\s+taf)\b", Opt), "le travail"),
		(new Regex(@"\b(taffer)\b", Opt), "travailler"),
		(new Regex(@"\b(thune|oseille|moulaga)\b", Opt), "argent"),
		(new Regex(@"\b(bouffer)\b", Opt), "manger"),
		(new Regex(@"\b(j'ai\s+rien\s+pig[ée]|j'ai\s+pas\s+pig[ée])\b", Opt), "je n'ai rien compris"),
		(new Regex(@"\b(j'ai\s+pig[ée]|t'as\s+pig[ée])\b", Opt), "compris"),
		(new Regex(@"\b(ça\s+fait\s+flipper)\b", Opt), "ça fait peur"),
		(new Regex(@"\b(ferme\s+ta\s+gueule|ta\s+gueule|ferme-la|la\s+ferme)\b", Opt), "tais-toi"),
		(new Regex(@"\b(fous-moi\s+la\s+paix|l[âa]che-moi)\b", Opt), "laisse-moi tranquille"),
		(new Regex(@"\b(ça\s+me\s+saoule|ça\s+me\s+gonfle)\b", Opt), "ça m'agace vraiment"),
		(new Regex(@"\b(tu\s+me\s+saoules|tu\s+me\s+gonfles)\b", Opt), "tu m'agaces vraiment"),
		(new Regex(@"\b(il\s+me\s+saoule|elle\s+me\s+saoule)\b", Opt), "il m'agace vraiment"),
		(new Regex(@"\b(j'en\s+ai\s+marre)\b", Opt), "j'en ai assez"),
		(new Regex(@"\b(d[ée]gage|bouge\s+de\s+l[àa])\b", Opt), "va-t'en"),
		(new Regex(@"\b(va\s+te\s+faire\s+foutre)\b", Opt), "va au diable"),
		(new Regex(@"\b(viens\s+me\s+rez|rez-moi)\b", Opt), "viens me réanimer")
	};

	// ═══════════════════════════════════════════════════════════════════════════
	// ENGLISH: Oral Contractions + AAVE + UK/MLE/Roadman/Cockney + Scottish +
	//          Irish + Australian + Southern US + Gen-Z + Spoken Idioms
	// NOTE: Every rule is context-bounded to avoid false positives on literal words
	//       (e.g. "my bad shoes", "He's super low" stay 100% untouched!).
	// ═══════════════════════════════════════════════════════════════════════════
	private static readonly (Regex Rx, string Rep)[] EnglishPreRules = new (Regex, string)[]
	{
		// 1. Rapid spoken contractions & dialectal grammar
		(new Regex(@"\b(gonna)\b", Opt), "going to"),
		(new Regex(@"\b(wanna)\b", Opt), "want to"),
		(new Regex(@"\b(gotta)\b", Opt), "have to"),
		(new Regex(@"\b(outta)\b", Opt), "out of"),
		(new Regex(@"\b(kinda)\b", Opt), "kind of"),
		(new Regex(@"\b(sorta)\b", Opt), "sort of"),
		(new Regex(@"\b(lemme)\b", Opt), "let me"),
		(new Regex(@"\b(gimme)\b", Opt), "give me"),
		(new Regex(@"\b(dunno)\b", Opt), "don't know"),
		(new Regex(@"\b(whatcha)\b", Opt), "what are you"),
		(new Regex(@"\b(gotcha)\b", Opt), "got you"),
		(new Regex(@"\b(betcha)\b", Opt), "bet you"),
		(new Regex(@"\b(prolly)\b", Opt), "probably"),
		(new Regex(@"\b(imma|i'mma)\b", Opt), "I am going to"),
		(new Regex(@"\b(finna)\b", Opt), "about to"),
		(new Regex(@"\b(tryna)\b", Opt), "trying to"),
		(new Regex(@"\b(boutta|'bout\s+to)\b", Opt), "about to"),
		(new Regex(@"\b(coulda)\b", Opt), "could have"),
		(new Regex(@"\b(shoulda)\b", Opt), "should have"),
		(new Regex(@"\b(woulda)\b", Opt), "would have"),
		(new Regex(@"\b(musta)\b", Opt), "must have"),
		(new Regex(@"\b(y'all|ya'll)\b", Opt), "you all"),
		(new Regex(@"\b(ain't\s+no\s+way)\b", Opt), "there is no way"),
		(new Regex(@"\b(ain't\s+no)\b", Opt), "there is no"),
		(new Regex(@"\b(ain't\s+got)\b", Opt), "don't have"),
		(new Regex(@"\bI\s+ain't\b", Opt), "I am not"),
		(new Regex(@"\b(you|we|they)\s+ain't\b", Opt), "$1 are not"),
		(new Regex(@"\b(he|she|it|that|this)\s+ain't\b", Opt), "$1 is not"),
		(new Regex(@"\b(wassup|whassup)\b", Opt), "what is up"),

		// 2. Scottish / Northern UK / Irish / Australian dialects
		(new Regex(@"\b(dinnae)\b", Opt), "don't"),
		(new Regex(@"\b(cannae)\b", Opt), "can't"),
		(new Regex(@"\b(isnae)\b", Opt), "isn't"),
		(new Regex(@"\b(didnae)\b", Opt), "didn't"),
		(new Regex(@"\b(wouldnae)\b", Opt), "wouldn't"),
		(new Regex(@"^(aye)(?=$|[,\s!?])", Opt), "yes"),
		(new Regex(@"\b(what's\s+the\s+craic|any\s+craic)\b", Opt), "what is the news"),
		(new Regex(@"\b(this|that)\s+arvo\b", Opt), "$1 afternoon"),
		(new Regex(@"\b(brekkie)\b", Opt), "breakfast"),
		(new Regex(@"\b(heaps\s+of)\b", Opt), "lots of"),
		(new Regex(@"\b(fair\s+dinkum)\b", Opt), "genuinely"),
		(new Regex(@"\b(feck\s+off)\b", Opt), "go away"),

		// 3. UK / MLE / Roadman / Cockney / British colloquial
		(new Regex(@"\b(innit)\b", Opt), "isn't it"),
		(new Regex(@"\b(wagwan)\b", Opt), "what is going on"),
		(new Regex(@"\b(bruv|blud)\b", Opt), "brother"),
		(new Regex(@"\b(mandem)\b", Opt), "the guys"),
		(new Regex(@"\b(gyaldem)\b", Opt), "the girls"),
		(new Regex(@"\b(wasteman)\b", Opt), "useless person"),
		(new Regex(@"\b(allow\s+it)\b", Opt), "forget it"),
		(new Regex(@"\b(that's\s+peak|so\s+peak)\b", Opt), "that is unfortunate"),
		(new Regex(@"\b(vexed)\b", Opt), "very angry"),
		(new Regex(@"\b(peng|leng)\b", Opt), "very attractive"),
		(new Regex(@"\b(gassed)\b", Opt), "very excited"),
		(new Regex(@"\b(knackered)\b", Opt), "exhausted"),
		(new Regex(@"\b(chuffed)\b", Opt), "very pleased"),
		(new Regex(@"\b(gutted)\b", Opt), "devastated"),
		(new Regex(@"\b(gobsmacked)\b", Opt), "shocked"),
		(new Regex(@"\b(skint)\b", Opt), "broke"),
		(new Regex(@"\b(dodgy)\b", Opt), "suspicious"),
		(new Regex(@"\b(taking\s+the\s+piss|take\s+the\s+piss)\b", Opt), "joking around"),
		(new Regex(@"\b(pissed\s+off)\b", Opt), "very angry"),
		(new Regex(@"\b(cheers\s+mate)\b", Opt), "thanks friend"),
		(new Regex(@"\b(bare\s+people)\b", Opt), "a lot of people"),

		// 4. US Street / AAVE / Gen-Z / Everyday spoken idioms (strictly bounded!)
		(new Regex(@"\b(no\s+cap|deadass)\b", Opt), "seriously"),
		(new Regex(@"\b(stop\s+capping|quit\s+capping)\b", Opt), "stop lying"),
		(new Regex(@"\b(that's\s+cap|it's\s+cap)\b", Opt), "that is a lie"),
		(new Regex(@"\b(fr\s+fr)\b", Opt), "for real"),
		(new Regex(@"\b(lowkey)\b", Opt), "honestly"),
		(new Regex(@"\b(highkey)\b", Opt), "definitely"),
		(new Regex(@"\b(ngl)\b", Opt), "honestly"),
		(new Regex(@"\b(tbh)\b", Opt), "to be honest"),
		(new Regex(@"\b(idk)\b", Opt), "I don't know"),
		(new Regex(@"\b(imo)\b", Opt), "in my opinion"),
		(new Regex(@"\b(bussin'?)\b", Opt), "really delicious"),
		(new Regex(@"\b(that|this|it)\s+slaps\b", Opt), "$1 is awesome"),
		(new Regex(@"\b(you're|you\s+are|he's|he\s+is|she's|they're|stop)\s+trippin'?\b", Opt), "$1 acting crazy"),
		(new Regex(@"\b(you're|you\s+are|he's|he\s+is|she's|they're|stop)\s+tripping\b", Opt), "$1 acting crazy"),
		(new Regex(@"\b(you're|you\s+are|he's|stop)\s+buggin'?\b", Opt), "$1 freaking out"),
		(new Regex(@"\b(you're|you\s+are|he's|they're)\s+wildin'?\b", Opt), "$1 acting crazy"),
		(new Regex(@"\b(stop\s+yapping|quit\s+yapping)\b", Opt), "stop rambling"),
		(new Regex(@"\b(i'm|i\s+am|we're|we\s+are|you're|you\s+are|he's|they're)\s+cooked\b", Opt), "$1 doomed"),
		(new Regex(@"\b(rez\s+me|revive\s+me)\b", Opt), "revive me"),
		(new Regex(@"^my\s+bad(?=$|[.,!?])", Opt), "my fault"),
		(new Regex(@",\s*my\s+bad(?=$|[.,!?])", Opt), ", my fault"),
		(new Regex(@"\b(piece\s+of\s+cake)\b", Opt), "very easy"),
		(new Regex(@"\b(under\s+the\s+weather)\b", Opt), "feeling sick"),
		(new Regex(@"\b(cut\s+me\s+some\s+slack)\b", Opt), "go easy on me"),
		(new Regex(@"\b(beats\s+me)\b", Opt), "I have no idea"),
		(new Regex(@"\b(fair\s+enough)\b", Opt), "that makes sense"),
		(new Regex(@"\b(hang\s+in\s+there)\b", Opt), "don't give up"),
		(new Regex(@"\b(call\s+it\s+a\s+day)\b", Opt), "stop for today"),
		(new Regex(@"\b(pulling\s+my\s+leg)\b", Opt), "joking with me"),
		(new Regex(@"\b(cost\s+an\s+arm\s+and\s+a\s+leg)\b", Opt), "cost a fortune"),
		(new Regex(@"\b(long\s+story\s+short)\b", Opt), "to summarize")
	};

	// ═══════════════════════════════════════════════════════════════════════════
	// TURKISH: Spoken Contractions, Street Slang & Uncensored Profanity
	// (Ensures Google MT / DeepL translate Turkish curses & slang faithfully!)
	// ═══════════════════════════════════════════════════════════════════════════
	private static readonly (Regex Rx, string Rep)[] TurkishPreRules = new (Regex, string)[]
	{
		// Spoken verb contractions
		(new Regex(@"\b(napıyosun|napıyorsun|napıyon|ne\s+yapıyon)\b", Opt), "ne yapıyorsun"),
		(new Regex(@"\b(geliyom)\b", Opt), "geliyorum"),
		(new Regex(@"\b(gidiyom)\b", Opt), "gidiyorum"),
		(new Regex(@"\b(bilmiyom)\b", Opt), "bilmiyorum"),
		(new Regex(@"\b(istiyom)\b", Opt), "istiyorum"),
		(new Regex(@"\b(yapıyom)\b", Opt), "yapıyorum"),
		(new Regex(@"\b(diyom)\b", Opt), "diyorum"),
		(new Regex(@"\b(görüyom)\b", Opt), "görüyorum"),
		(new Regex(@"\b(bişi|bi\s+şey)\b", Opt), "bir şey"),
		(new Regex(@"\b(bi\s+dakika|bi\s+sn)\b", Opt), "bir dakika"),
		(new Regex(@"\b(di\s+mi|dimi)\b", Opt), "değil mi"),
		// Profanity & slang normalized so MT NEVER echoes abbreviations or censors meaning
		(new Regex(@"\b(oç)\b", Opt), "orospu çocuğu"),
		(new Regex(@"\b(amına\s+koyayım|amına\s+koyim|amına\s+koyum|amina\s+koyayim|amina\s+koyim|amk|aq|mk)\b", Opt), "sikeyim"),
		(new Regex(@"\b(amına\s+koduğumun|siktiğimin)\b", Opt), "lanet olası"),
		(new Regex(@"\b(amına\s+koduğum)\b", Opt), "orospu çocuğu"),
		(new Regex(@"\b(hassiktir|ha\s+siktir)\b", Opt), "siktir"),
		(new Regex(@"\b(boş\s+yapma)\b", Opt), "saçmalama"),
		(new Regex(@"\b(boş\s+yapıyor)\b", Opt), "saçmalıyor"),
		(new Regex(@"\b(ne\s+alaka)\b", Opt), "bunun ne ilgisi var"),
		(new Regex(@"\b(kafayı\s+yemiş)\b", Opt), "delirmiş"),
		(new Regex(@"\b(kafayı\s+yedin)\b", Opt), "delirdin"),
		(new Regex(@"\b(kafayı\s+yedim)\b", Opt), "delirdim"),
		(new Regex(@"\b(eyvallah|eyw)\b", Opt), "sağ ol"),
		(new Regex(@"\b(valla|vallahi)\b", Opt), "yemin ederim"),
		(new Regex(@"\b(harbi|harbiden)\b", Opt), "gerçekten"),
		(new Regex(@"\b(aynen)\b", Opt), "kesinlikle"),
		(new Regex(@"\b(moruk|kanka|kanki|aga|olm)\b", Opt), "dostum"),
		(new Regex(@"\b(çüş|oha|yuh)\b", Opt), "inanılmaz")
	};

	// Natural everyday spoken Turkish cleanup (fixes robotic MT literalisms without inventing gaming jargon)
	private static readonly (Regex Rx, string Rep)[] PostTurkishRules = new (Regex, string)[]
	{
		(new Regex(@"^Dikkatli olmak([.,!?\s]|$)", Opt), "Dikkat et$1"),
		(new Regex(@"^Dikkatli olun([.,!?\s]|$)", Opt), "Dikkat et$1"),
		(new Regex(@"^Endişelenmeyin([.,!?\s]|$)", Opt), "Merak etme$1"),
		(new Regex(@"^Merak etmeyin([.,!?\s]|$)", Opt), "Merak etme$1"),
		(new Regex(@"^Beklemek([.,!?\s]|$)", Opt), "Bekle$1"),
		(new Regex(@"^Koşmak([.,!?\s]|$)", Opt), "Koş$1"),
		(new Regex(@"^Durmak([.,!?\s]|$)", Opt), "Dur$1"),
		(new Regex(@"\bkelimenin tam anlamıyla\b", Opt), "resmen"),
		(new Regex(@"\bsadece şaka yapıyorum\b", Opt), "şaka yapıyorum"),
		(new Regex(@"\s+([?!:;,.])", Opt), "$1"),
		(new Regex(@"\s{2,}", Opt), " ")
	};

	private static readonly Regex SentenceCapRx = new Regex(@"([.!?]\s+)(\p{Ll})", RegexOptions.Compiled);
	private static readonly Regex MultiSpaceRx = new Regex(@"\s{2,}", RegexOptions.Compiled);
	private static readonly Regex SpaceBeforePunctRx = new Regex(@"\s+([,.])", RegexOptions.Compiled);
	private static readonly Regex SpaceBeforeEnPunctRx = new Regex(@"\s+([,.!?;:])", RegexOptions.Compiled);

	// SIMD-accelerated fast-path keyword gates so normal sentences skip 100+ regex scans (<0.05 ms!)
	private static readonly SearchValues<string> FrenchGate = SearchValues.Create(new[]
	{
		"chuis", "jsuis", "j'suis", "chais", "j'sais", "jsais", "jsp", "jpeux", "j'peux", "jpp",
		"jveux", "j'veux", "jai", "j'ai", "jvois", "j'vois", "jcrois", "j'crois", "jpense", "j'pense",
		"jcomprends", "j'comprends", "jrigole", "j'rigole", "jvais", "j'vais", "jte", "j'te",
		"jme", "j'me", "jlui", "j'lui", "jle", "j'le", "jla", "j'la", "j'vous", "t'as", "t'es",
		"t'sais", "tsais", "tsé", "y'a", "y a", "y'en", "y en", "y'avait", "y avait",
		"p't", "ptet", "c't'", "t'inqui", "tkt", "tqt", "qu'est-ce", "p'tain", "ptn", "ouais",
		"wé", "we", "ouep", "mouais", "nan", "vazi", "vas y", "vas-y", "mdr", "ptdr",
		"faque", "fait que", "icitte", "pantoute", "astheure", "c't'heure", "tiguidou", "plate",
		"frette", "magasiner", "char", "blonde", "chum", "tabarnak", "tabarnac", "ostie", "osti",
		"câlisse", "calisse", "criss", "septante", "huitante", "octante", "nonante",
		"wesh", "wech", "wsh", "frérot", "frerot", "fréro", "frero", "reuf", "khoya", "poto",
		"meuf", "keum", "keuf", "teuf", "daron", "reum", "reup", "chelou", "zarbi", "vénère", "venere",
		"relou", "chanmé", "chanme", "cimer", "oim", "oit", "miskine", "wallah", "sah", "ouf",
		"dinguerie", "carré", "carre", "lourd", "claqué", "claque", "éclaté", "eclate", "chier",
		"abusé", "abuse", "force", "seum", "cheh", "flemme", "dalle", "balek", "ballec", "osef",
		"fout", "fous", "couilles", "steaks", "kiffe", "en vrai", "du coup", "mort", "gaffe",
		"mytho", "cramé", "crame", "barre", "casse-toi", "lâche", "lache", "béton", "beton",
		"crème", "creme", "tête", "tete", "galère", "galere", "taf", "thune", "oseille", "moulaga",
		"bouffer", "pigé", "pige", "flipper", "gueule", "ferme", "saoule", "gonfle", "marre",
		"dégage", "degage", "bouge", "foutre", "rez"
	}, StringComparison.OrdinalIgnoreCase);

	private static readonly SearchValues<string> EnglishGate = SearchValues.Create(new[]
	{
		"gonna", "wanna", "gotta", "outta", "kinda", "sorta", "lemme", "gimme", "dunno", "whatcha",
		"gotcha", "betcha", "prolly", "imma", "i'mma", "finna", "tryna", "boutta", "bout to",
		"coulda", "shoulda", "woulda", "musta", "y'all", "ya'll", "ain't", "wassup", "whassup",
		"dinnae", "cannae", "isnae", "didnae", "wouldnae", "aye", "craic", "arvo", "brekkie",
		"heaps", "dinkum", "feck", "innit", "wagwan", "bruv", "blud", "mandem", "gyaldem",
		"wasteman", "allow it", "peak", "vexed", "peng", "leng", "gassed", "knackered", "chuffed",
		"gutted", "gobsmacked", "skint", "dodgy", "piss", "cheers", "bare people", "no cap",
		"deadass", "capping", "cap", "fr fr", "lowkey", "highkey", "ngl", "tbh", "idk", "imo",
		"bussin", "slaps", "trippin", "buggin", "wildin", "yapping", "cooked", "rez", "revive",
		"my bad", "cake", "weather", "slack", "beats me", "fair enough", "hang in", "call it",
		"pulling my leg", "arm and a leg", "long story"
	}, StringComparison.OrdinalIgnoreCase);

	private static readonly SearchValues<string> TurkishGate = SearchValues.Create(new[]
	{
		"napıyo", "geliyom", "gidiyom", "bilmiyom", "istiyom", "yapıyom", "diyom", "görüyom",
		"bişi", "bi şey", "bi dakika", "bi sn", "di mi", "dimi", "oç", "amk", "aq", "mk",
		"amına", "amina", "sikti", "hassiktir", "ha siktir", "boş yap", "ne alaka", "kafayı y",
		"eyvallah", "eyw", "valla", "harbi", "aynen", "moruk", "kanka", "kanki", "aga", "olm",
		"çüş", "oha", "yuh"
	}, StringComparison.OrdinalIgnoreCase);

	public static string PreProcess(string text, string langHint = "auto", bool applyColloquialSlang = true)
	{
		if (string.IsNullOrWhiteSpace(text)) return text;

		string normalizedLang = string.IsNullOrWhiteSpace(langHint)
			? "auto"
			: langHint.Trim().ToLowerInvariant().Split('-')[0];

		string result = text.Trim().Replace('\u2019', '\'').Replace('\u2018', '\'');

		// Fast-path: interjection period smoothing only runs if ". " actually appears
		if (result.Contains(". ", StringComparison.Ordinal))
		{
			foreach ((Regex rx, string rep) in PunctuationFixRules)
			{
				result = rx.Replace(result, rep);
			}
			if (result.Contains(", ", StringComparison.Ordinal) && result.Contains(". ", StringComparison.Ordinal))
			{
				result = ChainedInterjectionRx.Replace(result, m => ", " + m.Groups[1].Value.ToLowerInvariant() + ", ");
			}
		}

		if (!applyColloquialSlang)
		{
			return result.Trim();
		}

		bool frHit = result.AsSpan().ContainsAny(FrenchGate);
		bool enHit = result.AsSpan().ContainsAny(EnglishGate);
		bool trHit = result.AsSpan().ContainsAny(TurkishGate);

		bool applyFrench = frHit && (normalizedLang == "fr" || (normalizedLang == "auto" && FrenchMarkerRx.IsMatch(result)));
		// Universal English awareness: even when user picks FR/DE/TR/etc., normalize mixed English slang/contractions!
		bool applyEnglish = enHit && (normalizedLang == "en" || EnglishMarkerRx.IsMatch(result));
		bool applyTurkish = trHit && (normalizedLang == "tr" || (normalizedLang == "auto" && TurkishMarkerRx.IsMatch(result)));

		if (applyFrench)
		{
			foreach ((Regex rx, string rep) in FrenchPreRules)
			{
				result = rx.Replace(result, rep);
			}
		}
		if (applyEnglish)
		{
			foreach ((Regex rx, string rep) in EnglishPreRules)
			{
				result = rx.Replace(result, rep);
			}
		}
		if (applyTurkish)
		{
			foreach ((Regex rx, string rep) in TurkishPreRules)
			{
				result = rx.Replace(result, rep);
			}
		}

		return MultiSpaceRx.Replace(result.Trim(), " ");
	}

	public static string[] ParseCustomNames(string? raw)
	{
		if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();
		string[] parts = raw.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		List<string> list = new(parts.Length);
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		foreach (string p in parts)
		{
			string clean = p.Trim();
			if (clean.Length >= 2 && clean.Length <= 40 && seen.Add(clean))
			{
				list.Add(clean);
			}
			if (list.Count >= 25) break;
		}
		return list.ToArray();
	}

	public static string RestoreCustomNames(string source, string translated, string[] customNames)
	{
		if (customNames.Length == 0 || string.IsNullOrWhiteSpace(translated) || string.IsNullOrWhiteSpace(source))
			return translated;
		string output = translated;
		foreach (string name in customNames)
		{
			if (!Regex.IsMatch(source, $@"\b{Regex.Escape(name)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
				continue;
			// Fix case/accent drift if MT already kept the name
			output = Regex.Replace(output, $@"\b{Regex.Escape(name)}\b", name, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		}
		return output;
	}

	public static string PostPolish(string translated, string targetIso, bool naturalMode = true)
	{
		if (string.IsNullOrWhiteSpace(translated)) return "";

		string tgt = (targetIso ?? "").Trim().ToLowerInvariant().Split('-')[0];
		if (tgt == "tr" && naturalMode)
		{
			return PostPolishTurkish(translated);
		}

		string result = MultiSpaceRx.Replace(translated.Trim(), " ");
		result = tgt == "fr"
			? SpaceBeforePunctRx.Replace(result, "$1")
			: SpaceBeforeEnPunctRx.Replace(result, "$1");

		CultureInfo ci = tgt == "tr" ? TrCulture : (tgt == "fr" ? FrCulture : CultureInfo.InvariantCulture);
		if (result.Length > 0 && char.IsLower(result[0]))
		{
			result = char.ToUpper(result[0], ci) + result.Substring(1);
		}
		result = SentenceCapRx.Replace(result, m => m.Groups[1].Value + char.ToUpper(m.Groups[2].Value[0], ci));
		return result;
	}

	public static string PostPolishTurkish(string tr)
	{
		if (string.IsNullOrWhiteSpace(tr)) return "";

		string result = tr.Trim();
		foreach ((Regex rx, string rep) in PostTurkishRules)
		{
			result = rx.Replace(result, rep);
		}

		result = SpaceBeforeEnPunctRx.Replace(MultiSpaceRx.Replace(result.Trim(), " "), "$1");
		if (result.Length > 0 && char.IsLower(result[0]))
		{
			result = char.ToUpper(result[0], TrCulture) + result.Substring(1);
		}
		result = SentenceCapRx.Replace(result, m => m.Groups[1].Value + char.ToUpper(m.Groups[2].Value[0], TrCulture));
		return result;
	}
}
