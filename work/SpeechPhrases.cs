using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CanliCeviri;

// Whole utterances only. Never replace a substring inside a longer
// sentence, where the tense, negation or subject could be different.
internal static class SpeechPhrases
{
    private static readonly Dictionary<(string,string),string[]> Entries=new();
    private static readonly string[] Languages={"tr","en","fr","de","es","ru"};
    private static readonly Regex Spaces=new(@"\s+",RegexOptions.Compiled);
    private static string Key(string s) => Spaces.Replace(s.Trim().TrimStart('¿','¡').TrimEnd('.','?','!').TrimEnd()
        .Replace('’','\'').Replace('İ','i').ToLowerInvariant()," ");

    static SpeechPhrases()
    {
        foreach(string row in Tables.Split('\n',StringSplitOptions.RemoveEmptyEntries))
        {
            string[] cells=row.Trim().Split('|');
            for(int i=0;i<cells.Length;i++)
                foreach(var phrase in cells[i].Split('/'))
                    Entries.TryAdd((Languages[i],Key(phrase)),cells);
        }
    }

    private static readonly Regex Breaks=new(@"(?<=[.!?])\s+",RegexOptions.Compiled);
    internal static string? Lookup(string text,string src,string tgt)
    {
        if(text.Length>360)return null;
        text=text.Trim();
        if(Whole(text,src,tgt) is string direct) return direct;
        if(!Breaks.IsMatch(text)) return null;
        var sentences=Breaks.Split(text);
        // Never translate only a fragment or discard an unknown qualification.
        for(int i=0;i<sentences.Length;i++){
            string? translated=Whole(sentences[i],src,tgt);
            if(translated==null) return null;
            sentences[i]=translated;
        }
        return string.Join(" ",sentences);
    }
    internal static bool IsKnownShort(string text, string src)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 40) return false;
        return Entries.ContainsKey((src, Key(text)));
    }

    private static string? Whole(string text,string src,string tgt)
    {
        if(text.Length>90 || !Entries.TryGetValue((src,Key(text)),out var cells)) return null;
        int idx=Array.IndexOf(Languages,tgt);
        if(idx<0 || idx>=cells.Length) return null;
        string output=cells[idx].Split('/')[0];
        if(output.EndsWith('?')) return output;
        return output+(text.TrimEnd() switch {var s when s.EndsWith('!')=>"!",var s when s.EndsWith('?')=>"?",_=>"."});
    }

    private const string Tables="""
Naber kanka?/N'aber kanka?/Nasılsın kardeşim?|What's up bro?/What's good bro?/Wassup bro?|Wesh frérot ça dit quoi ?/Wesh frérot, ça dit quoi ?/Ça dit quoi frérot ?/Wesh mon gars
Sorun yok kanka|No worries bro/You're good bro|T'inquiète frérot/T'inquiète pas mon gars/Tranquille chef
Beni mi trollüyorsun?/Benimle dalga mı geçiyorsun?|Are you messing with me?/Are you trolling me?|Tu te fous de moi ?/Tu te paies ma tête ?
Sikimde bile değil/Umurumda bile değil lan|I don't give a fuck|J'en ai rien à foutre/J'en ai rien à battre/Je m'en bats les couilles
Harbi ciddi misin sen?/Harbi mi?|Are you for real?/You for real?|T'es sérieux là ?/T'es sérieux là toi ?
Kanka kafayı mı yedin?|Bro have you lost your mind?|Frérot, t'as pété un câble ?/Frérot, t'as pété un câble ou quoi ?
Ne anlatıyon amk?/Ne anlatıyorsun amına koyayım?|What the fuck are you talking about?|Mais tu racontes quoi, putain ?
Şaka yapıyorum/Şaka yapıyom|I'm kidding/Just kidding|Je rigole/Je déconne/Je plaisante
Şaka yaptım|I was joking|Je rigolais/Je déconnais
Yeter artık|That's enough/Enough already|Ça suffit maintenant/Ça suffit là
Cidden sinirlendim|I'm really annoyed|J'ai trop le seum/J'ai grave le seum
Tabii canım/Tabii tabii|Yeah right|Ouais c'est ça/Ouais ouais c'est ça
Acele et/Acele etsene|Hurry up|Dépêche-toi/Grouille-toi/Fais vite
İyi misin kanka?|Are you alright bro?/You good bro?|Ça va frérot ?/Ça va mon gars ?/Ça va mon frère ?
Hiçbir şey anlamadım/Hiç bi şey anlamadım|I didn't understand a thing|J'ai rien capté/J'ai rien compris/J'ai pas capté
Bekle geliyorum/Bekle geliyom|Wait I'm coming|Attends j'arrive/Attends, j'arrive
Bağlantım koptu/Oyundan düştüm|I got disconnected|J'ai été déconnecté/J'ai déco
Çok lag var/Oyun kasıyor|It's lagging a lot|Ça lag trop/Ça rame grave
Neredesin kanka?/Nerdesin kanka?|Where are you bro?|T'es où frérot ?/T'es où mon gars ?
Takılma buna/Boş ver gitsin|Don't worry about it|Laisse béton/Laisse tomber ça
Ne oluyor burada?|What's going on here?|Ça fait quoi ici ?/Qu'est-ce qui se passe ici ?
Sorun ne?/Sıkıntı ne?|What's wrong?/What's the problem?|Y a quoi ?/C'est quoi le problème ?/Quel est le souci ?
Beni duyabiliyor musun?/Sesim geliyor mu?/Sesim geliyo mu?/Beni duyuyor musun?/Beni duyuyo musun?/Duyuyor musun beni?/Sesimi duyuyor musun?|Can you hear me?/Do you hear me?|Tu m'entends ?/Est-ce que tu m'entends ?/Tu peux m'entendre ?|Hörst du mich?/Kannst du mich hören?|¿Me escuchas?/¿Puedes oírme?|Ты меня слышишь?
Seni duyamıyorum/Seni duyamıyom/Sesin gelmiyor/Sesin gelmiyo/Seni duymuyorum/Seni duymuyom|I can't hear you/I cannot hear you|Je ne t'entends pas/Je t'entends pas|Ich kann dich nicht hören|No te oigo/No te escucho|Я тебя не слышу
Seni duyabiliyorum|I can hear you|Je t'entends|Ich höre dich|Te oigo|Я тебя слышу
Sesin kesiliyor|You're cutting out/Your voice is cutting out|Ta voix coupe|Deine Stimme setzt aus|Se te corta la voz|Твой голос прерывается
Mikrofonun kapalı|Your mic is muted/Your microphone is muted|Ton micro est coupé|Dein Mikrofon ist stummgeschaltet|Tu micrófono está silenciado|У тебя выключен микрофон
Bir daha söyler misin?/Tekrar eder misin?|Can you repeat that?/Can you say that again?|Tu peux répéter ?/Tu peux répéter ça ?|Kannst du das wiederholen?|¿Puedes repetirlo?|Можешь повторить?
Ne dedin?|What did you say?/What'd you say?|Qu'est-ce que tu as dit ?/T'as dit quoi ?/Tu as dit quoi ?|Was hast du gesagt?|¿Qué dijiste?|Что ты сказал?
Ne demek istiyorsun?|What do you mean?|Qu'est-ce que tu veux dire ?/Tu veux dire quoi ?|Was meinst du?|¿Qué quieres decir?|Что ты имеешь в виду?
Anlamıyorum|I don't understand/I do not understand|Je ne comprends pas/Je comprends pas|Ich verstehe nicht|No entiendo|Я не понимаю
Bilmiyorum|I don't know/I do not know|Je ne sais pas/Je sais pas/J'sais pas|Ich weiß nicht|No lo sé|Я не знаю
Hiçbir fikrim yok|I have no idea|Je n'en ai aucune idée/J'en ai aucune idée|Ich habe keine Ahnung|No tengo ni idea|Понятия не имею
Neredesin?/Nerdesin?/Nerdesin sen?|Where are you?/Where are you at?|Où es-tu ?/Tu es où ?/T'es où ?|Wo bist du?|¿Dónde estás?|Где ты?
Nereye gidiyorsun?|Where are you going?|Où vas-tu ?/Tu vas où ?|Wohin gehst du?|¿Adónde vas?|Куда ты идёшь?
Nereye gidiyoruz?|Where are we going?|On va où ?/Où est-ce qu'on va ?|Wohin gehen wir?|¿Adónde vamos?|Куда мы идём?
Ne yapıyorsun?/Napıyon?/Napıyosun?/N’apıyorsun?/Ne yapıyon?|What are you doing?|Qu'est-ce que tu fais ?/Tu fais quoi ?|Was machst du?|¿Qué estás haciendo?|Что ты делаешь?
Ne oldu?|What happened?|Qu'est-ce qui s'est passé ?|Was ist passiert?|¿Qué pasó?|Что случилось?
İyi misin?|Are you okay?/Are you ok?/Are you alright?|Tu vas bien ?|Geht es dir gut?/Geht's dir gut?|¿Estás bien?|Ты в порядке?
Beni bekle|Wait for me|Attends-moi/Attends moi|Warte auf mich|Espérame|Подожди меня
Bir saniye bekle|Wait a second/Hold on a second/Wait a sec|Attends une seconde|Warte eine Sekunde|Espera un segundo|Подожди секунду
Hemen döneceğim|I'll be right back/I will be right back/Be right back|Je reviens tout de suite|Ich bin gleich zurück|Vuelvo enseguida|Я сейчас вернусь
Yoldayım|I'm on my way/I am on my way/On my way|Je suis en route|Ich bin unterwegs|Estoy en camino|Я в пути
Geliyorum/Geliyom|I'm coming/I am coming|J'arrive|Ich komme|Ya voy|Я иду
Buradayım|I'm here/I am here|Je suis là/Je suis ici|Ich bin hier|Estoy aquí|Я здесь
Tam arkandayım|I'm right behind you/I am right behind you|Je suis juste derrière toi|Ich bin direkt hinter dir|Estoy justo detrás de ti|Я прямо за тобой
Arkandayım|I'm behind you/I am behind you|Je suis derrière toi|Ich bin hinter dir|Estoy detrás de ti|Я за тобой
Arkana bak|Look behind you|Regarde derrière toi|Schau hinter dich|Mira detrás de ti|Посмотри назад
Arkanda biri var|There's someone behind you/There is someone behind you|Il y a quelqu'un derrière toi/Y a quelqu'un derrière toi|Da ist jemand hinter dir|Hay alguien detrás de ti|За тобой кто-то есть
Dikkat et|Watch out/Be careful|Fais attention/Fais gaffe|Pass auf|Ten cuidado|Осторожно
Beni takip et|Follow me|Suis-moi/Suis moi|Folge mir|Sígueme|Следуй за мной
Benimle gel|Come with me|Viens avec moi|Komm mit mir|Ven conmigo|Пойдём со мной
Buraya gel|Come here/Come over here|Viens ici/Viens là|Komm her|Ven aquí|Иди сюда
Burada kal|Stay here|Reste ici|Bleib hier|Quédate aquí|Оставайся здесь
Oraya gitme|Don't go there/Do not go there|N'y va pas|Geh nicht dorthin|No vayas allí|Не ходи туда
Kıpırdama|Don't move/Do not move|Ne bouge pas/Bouge pas|Beweg dich nicht|No te muevas|Не двигайся
Ateş etme|Don't shoot/Do not shoot|Ne tire pas/Tire pas|Nicht schießen|No dispares|Не стреляй
Bana yardım et|Help me|Aide-moi/Aide moi|Hilf mir|Ayúdame|Помоги мне
Yardıma ihtiyacım var|I need help|J'ai besoin d'aide|Ich brauche Hilfe|Necesito ayuda|Мне нужна помощь
Beni koru|Cover me|Couvre-moi/Couvre moi|Gib mir Deckung|Cúbreme|Прикрой меня
Beni canlandır|Revive me/Rez me|Réanime-moi/Rez-moi
Mermim bitti|I'm out of ammo/I'm out of ammunition|Je n'ai plus de munitions
Silahımı dolduruyorum|I'm reloading/Reloading|Je recharge
Hazır mısın?|Are you ready?|Tu es prêt ?/T'es prêt ?/T'es prête ?|Bist du bereit?|¿Estás listo?|Ты готов?
Hadi gidelim|Let's go|On y va/Allons-y|Los geht's|Vamos|Пошли
Endişelenme|Don't worry/Do not worry|Ne t'inquiète pas/T'inquiète pas|Mach dir keine Sorgen|No te preocupes|Не волнуйся
Sorun değil|No problem/No worries|Pas de problème/Pas de souci|Kein Problem|No hay problema|Без проблем
Benim hatam|My bad/My fault/It's my fault|C'est ma faute|Mein Fehler|Es mi culpa|Моя вина
Şaka yapıyorum|I'm kidding/Just kidding/I'm just kidding|Je plaisante/Je rigole|Ich mache nur Spaß|Es broma|Я шучу
Teşekkür ederim/Teşekkürler|Thank you/Thanks|Merci|Danke|Gracias|Спасибо
Çok teşekkür ederim|Thank you so much/Thanks a lot/Thank you very much|Merci beaucoup|Vielen Dank|Muchas gracias|Большое спасибо
Rica ederim|You're welcome|Je t'en prie/De rien|Gern geschehen|De nada|Не за что
Görüşürüz|See you later/See you|À plus tard/À plus|Bis später|Hasta luego|До встречи
Evet|Yes/Yeah/Yep|Oui/Ouais
Hayır|No/Nope|Non
Dur|Stop|Arrête
Bekle|Wait|Attends
Lütfen|Please|S'il te plaît
Belki|Maybe|Peut-être
Kesinlikle|Absolutely|Absolument
Anladım|Got it/I understand|J'ai compris/Je comprends
Seni görebiliyorum|I can see you|Je te vois
Seni göremiyorum|I can't see you/I cannot see you|Je ne te vois pas/Je te vois pas
Beni görebiliyor musun?|Can you see me?|Tu me vois ?/Est-ce que tu me vois ?
Artık seni duyabiliyorum|I can hear you now/Now I can hear you|Maintenant je t'entends/Je t'entends maintenant
Hâlâ seni duyamıyorum|I still can't hear you/I still cannot hear you|Je ne t'entends toujours pas
Sesin çok az geliyor|Your voice is very quiet/I can barely hear you|Je t'entends à peine
Sesin çok yüksek|You're too loud/Your voice is too loud|Tu parles trop fort
Biraz daha yüksek sesle konuşabilir misin?|Can you speak up?/Could you speak a little louder?|Tu peux parler plus fort ?
Biraz daha yavaş konuşabilir misin?|Can you speak a little slower?/Could you speak more slowly?|Tu peux parler plus lentement ?
Bağlantım koptu|I got disconnected/I lost connection|J'ai perdu la connexion
İnternetim çok yavaş|My internet is really slow|Ma connexion est très lente
Beni anlayabiliyor musun?|Can you understand me?|Tu me comprends ?
Seni anlıyorum|I understand you|Je te comprends
Seni anlamıyorum|I don't understand you/I do not understand you|Je ne te comprends pas/Je te comprends pas
Şimdi anladım|Now I get it/Now I understand/I get it now|Maintenant je comprends
Biliyorum|I know|Je sais
Emin değilim|I'm not sure/I am not sure|Je ne suis pas sûr/Je ne suis pas sûre/Je suis pas sûr
Emin misin?|Are you sure?|Tu es sûr ?/T'es sûr ?/T'es sûre ?
Sanmıyorum|I don't think so/I do not think so|Je ne crois pas/Je pense pas
Haklısın|You're right/You are right|Tu as raison/T'as raison
Yanılıyorsun|You're wrong/You are wrong|Tu as tort/T'as tort
Sana katılıyorum|I agree with you|Je suis d'accord avec toi
Sana katılmıyorum|I don't agree with you/I do not agree with you|Je ne suis pas d'accord avec toi
Ne söylemeye çalışıyorsun?|What are you trying to say?|Qu'est-ce que tu essaies de dire ?
Ne diyorsun?|What are you saying?|Tu dis quoi ?
Ne istiyorsun?|What do you want?|Tu veux quoi ?
Orada mısın?|Are you there?|Est-ce que tu es là ?
Hâlâ orada mısın?|Are you still there?|Est-ce que tu es toujours là ?
Biraz bekle|Hang on a minute/Wait a minute/Wait a moment|Attends une minute/Attends un peu
Gitme|Don't leave/Do not leave/Don't go/Do not go|Ne pars pas/Pars pas
Geri gel|Come back|Reviens
Gelemiyorum/Gelemiyom|I can't come/I cannot come|Je ne peux pas venir/Je peux pas venir
Gelebilirim|I can come|Je peux venir
Geç kalacağım|I'm going to be late/I will be late/I'll be late|Je vais être en retard
Seni bekliyorum|I'm waiting for you/I am waiting for you|Je t'attends
Herkes hazır mı?|Is everyone ready?/Is everybody ready?|Tout le monde est prêt ?
Hazırım|I'm ready/I am ready|Je suis prêt/Je suis prête
Henüz hazır değilim|I'm not ready yet/I am not ready yet|Je ne suis pas encore prêt/Je ne suis pas encore prête
Kendine dikkat et|Take care/Take care of yourself|Prends soin de toi
İyi geceler|Good night/Goodnight|Bonne nuit
Günaydın|Good morning
Nasılsın?|How are you?/How are you doing?|Comment vas-tu ?/Comment ça va ?
İyiyim|I'm fine/I am fine/I'm doing well|Je vais bien
Özür dilerim|I'm sorry/I am sorry|Je suis désolé/Je suis désolée
Bunu bilmiyordum|I didn't know that/I did not know that|Je ne savais pas ça
Hiçbir şey söylemedim|I didn't say anything/I did not say anything|Je n'ai rien dit/J'ai rien dit
Öyle demedim|I didn't say that/I did not say that|Je n'ai pas dit ça/J'ai pas dit ça
Onu kastetmedim|That's not what I meant/That is not what I meant|Ce n'est pas ce que je voulais dire
Söz veriyorum|I promise|Je te promets
Ne yapmam gerekiyor?|What am I supposed to do?/What do I need to do?|Qu'est-ce que je dois faire ?
Ne yapacağız?|What are we going to do?|Qu'est-ce qu'on va faire ?
Sola dön|Turn left|Tourne à gauche
Sağa dön|Turn right|Tourne à droite
Düz devam et|Go straight ahead/Keep going straight|Continue tout droit
Hareket etme|Stay still|Reste immobile
Bana bak|Look at me|Regarde-moi
Beni dinle|Listen to me|Écoute-moi
Yardım edebilir misin?|Can you help me?/Could you help me?|Tu peux m'aider ?
Bir şey duydum|I heard something|J'ai entendu quelque chose
Bir şey duymadım|I didn't hear anything/I did not hear anything|Je n'ai rien entendu
Başka kimse var mı?|Is anyone else here?/Is anybody else here?|Il y a quelqu'un d'autre ici ?
Tekrar deneyelim|Let's try again|On réessaie/Essayons encore
Bunu yapamam|I can't do that/I cannot do that|Je ne peux pas faire ça
Bunu yapabilirim|I can do that|Je peux faire ça
Benimle geliyor musun?|Are you coming with me?|Tu viens avec moi ?
Nereye gittin?|Where did you go?|Tu es allé où ?/T'es allé où ?
Seni bulamıyorum|I can't find you/I cannot find you|Je ne te trouve pas/Je te trouve pas
Naber?/Ne var ne yok?|What's up?/Wassup?/Wagwan?|Wesh ça dit quoi ?/Ça dit quoi ?/Quoi de neuf ?
İyiyim, sen nasılsın?|I'm good, you?/I'm doing good, how about you?|Ça va bien et toi ?/Tranquille et toi ?
Cidden mi?/Şaka mı yapıyorsun?|Are you serious?/For real?/Deadass?|T'es sérieux ?/Sérieux ?/Sans déconner ?
İmkânı yok/Hadi oradan|No way/Ain't no way|C'est pas possible/C'est mort/Y a pas moyen
Dalga mı geçiyorsun?|Are you kidding me?/Are you joking?/Are you taking the piss?|Tu rigoles ?/Tu te fous de moi ?/Tu blagues ?
Saçmalama/Saçmalık|That's nonsense/That's bullshit/Stop capping|N'importe quoi/Arrête de mytho
Önemli değil/Boş ver|Never mind/Forget it/Allow it|Laisse tomber/C'est pas grave/T'inquiète
Mantıklı/Haklısın bence|Fair enough/Makes sense|Ça se tient/C'est logique/C'est carré
Kulağa hoş geliyor/Olur|Sounds good/Bet/Say less|Ça marche/C'est carré/Ça me va
Tamamdır/Anlaştık|All good/Sorted/We're good|C'est bon/C'est réglé/Tiguidou
İyi misin kanka?|You good?/You alright mate?|Ça va frérot ?/T'es bien ?
Ben iyiyim, sağ ol|I'm good, thanks|Ça va merci/Tranquille merci
Hiç umurumda değil|I don't care at all/I couldn't care less|Je m'en balek/Je m'en fous/Osef
Hiç havamda değilim/Üşeniyorum|I don't feel like it/I can't be bothered|J'ai la flemme/J'ai trop la flemme
Çok sinirliyim/Sinir oldum|I'm so pissed off/I'm vexed|J'ai le seum/Je suis vénère
Oh olsun/İyi oldu sana|Serves you right|Cheh/Bien fait pour toi
Bayağı tuhaf/Çok garip|That's so weird/That's sus|C'est chelou/C'est trop chelou
Efsane/Harika bu|That's awesome/That slaps/It's lit|C'est lourd/C'est une dinguerie/C'est un truc de ouf
Çok kötü/Berbat|That's terrible/That's trash|C'est claqué au sol/C'est éclaté au sol/C'est nul à chier
Abartma/Aşırıya kaçma|Don't exaggerate/You're doing too much|Abuse pas/Tu forces/Arrête de forcer
Ne oluyor burada?|What the hell is going on?/What's going on here?|C'est quoi ce bordel ?/Qu'est-ce qui se passe ici ?
Görüşmeyeli uzun zaman oldu|Long time no see|Ça fait longtemps
Yemin ederim/Ciddiyim|I swear/No cap|Wallah/Je te jure
Ben kaçıyorum/Ben gidiyorum|I'm out/I'm heading out|Je me barre/Je m'en vais
Gidiyoruz/Kaçalım|Let's bounce/Let's head out|On se barre/On y va
Kapa çeneni/Sus|Shut up/Shut the fuck up|Ferme-la/Ta gueule/Ferme ta gueule/La ferme
Beni rahat bırak|Leave me alone|Fous-moi la paix/Laisse-moi tranquille
Bıktım artık/Canıma tak etti|I'm fed up/I've had enough|J'en ai marre/J'en peux plus
Çok can sıkıcı/Bıktırdı|That's so annoying|Ça me saoule/Ça me gonfle
Defol git/Çekil buradan|Get out of here/Get lost|Dégage/Casse-toi/Barre-toi
Delirdin mi sen?|Are you crazy?/Are you out of your mind?|T'es fou ?/T'es malade ?/Tu es fou ?
Kahretsin/Lanet olsun|Damn it/For fuck's sake|Putain/Putain de merde/Merde/Bordel
Bir dakika bekle|Hold on a sec/Hang on a second|Attends deux secondes/Attends une seconde
Bilmem/Hiç bilmiyorum|Beats me/Dunno|Chais pas/J'sais pas/Jsp
Teşekkürler dostum|Cheers mate/Thanks mate|Cimer frérot/Merci mon pote
Çok yorgunum/Bittim|I'm knackered/I'm exhausted|Je suis claqué/Je suis mort de fatigue
Çok açım|I'm starving|J'ai la dalle/Je meurs de faim
Sesin kesiliyor/Sesin kesiliyo|You're cutting out|Ta voix coupe|Deine Stimme setzt aus
Bir saniye bekle/Bi saniye bekle/Bi saniye beklesene|Wait a second|Attends une seconde|Warte eine Sekunde
Beni bekleme|Don't wait for me|Ne m'attends pas|Warte nicht auf mich
Gelme/Gelme buraya/Buraya gelme|Don't come here|Ne viens pas ici|Komm nicht hierher
Şimdi geliyorum/Şimdi geliyom|I'm coming now|J'arrive tout de suite|Ich komme jetzt
Seni anlamıyorum/Seni anlamıyom|I don't understand you|Je ne te comprends pas|Ich verstehe dich nicht
Bir daha söyler misin?/Tekrar eder misin?|Can you say that again?|Tu peux répéter ?|Kannst du das wiederholen?
Mikrofonun kapalı/Mikrofonun kapalı kalmış|Your mic is muted|Ton micro est coupé|Dein Mikro ist stummgeschaltet
Yardım et/Yardım etsene|Help me|Aide-moi|Hilf mir
Siktir git/Siktirip git|Fuck off/Get the fuck out|Va te faire foutre/Casse-toi|Verpiss dich|Vete a la mierda|Пошёл нахуй
Siktir/Siktir lan|Fuck/Fuck off|Putain/Va te faire foutre|Scheiße|Mierda|Блядь
Siktir et|Fuck it/Forget it|On s'en fout/Laisse tomber|Scheiß drauf|A la mierda|Да похуй
Hassiktir/Ha siktir|Oh fuck/Oh shit|Oh putain/Merde|Ach scheiße|Joder|Блядь
Amına koyayım/Amına koyim/Amına koyum/AMK/AQ/MK|Fuck/For fuck's sake|Putain/Putain de merde|Verdammt noch mal|Joder|Блядь
Sikerim/Sikeyim/Sikerim böyle işi|Fuck this/Fuck it|J'emmerde ça/Putain de merde|Scheiß drauf|Que le jodan|Пошло оно нахуй
Ananı sikeyim/Ananı sikerim|Fuck you/Motherfucker|Nique ta mère/Va te faire foutre|Fick dich|Me cago en tu madre|Твою мать
Götünü sikeyim|Fuck you|Va te faire enculer|Fick dich|Que te den por culo|Пошёл нахуй
Orospu çocuğu/OÇ/Oruspu çocuğu|Motherfucker/Son of a bitch|Fils de pute|Hurensohn|Hijo de puta|Сукин сын
Piç/Piç kurusu|Bastard/Asshole|Bâtard/Enfoiré|Bastard|Cabrón|Ублюдок
Göt/Götveren|Asshole|Connard/Trou du cul|Arschloch|Gilipollas|Мудак
Yarrak/Yarrağım|Dick/Bullshit|Bite/Conneries|Schwanz|Polla|Хуй
Bok/Bok gibi|Shit/Like shit|Merde/C'est de la merde|Scheiße|Mierda|Говно
Sus lan/Kes sesini/Kapa çeneni lan|Shut the fuck up|Ferme ta gueule/Ta gueule|Halt die Fresse|Cállate la boca|Заткнись нахуй
Boş yapma/Boş yapma lan|Stop talking shit/Stop talking nonsense|Arrête de dire de la merde/Arrête de raconter n'importe quoi|Laber keinen Scheiß|No digas tonterías|Не неси чушь
Ne alaka?/Ne alaka lan?|What the hell does that have to do with it?|Quel rapport ?/N'importe quoi ?|Was hat das damit zu tun?|¿Qué tiene que ver?|При чём тут это?
Mal mısın?/Salak mısın?/Aptal mısın?|Are you fucking stupid?/Are you dumb?|T'es con ou quoi ?/T'es débile ?|Bist du blöd?|¿Eres idiota?|Ты тупой?
Gerizekalı/Salak/Mal|Idiot/Dumbass|Connard/Débile|Idiot|Idiota|Идиот
Kafayı yedin/Kafayı mı yedin?|Have you lost your mind?|T'as perdu la tête ?|Bist du verrückt?|¿Te has vuelto loco?|Ты с ума сошёл?
Kafayı yemiş|He's lost his mind|Il est taré|Der spinnt komplett|Está loco|Совсем поехал
Bana ne/Bana ne lan|Why should I care?|Qu'est-ce que ça peut me faire ?|Ist mir scheißegal|Me da igual|Мне похуй
Sana ne/Sana ne lan|None of your business|C'est pas tes oignons/De quoi tu te mêles ?|Geht dich nichts an|No es asunto tuyo|Не твоё дело
Eyvallah/Eyw|Thanks bro/Appreciate it|Merci frérot/Cimer|Danke Bruder|Gracias tío|Спасибо брат
Aynen/Aynen öyle|Exactly/For real|Exactement/Carrément|Genau|Exacto|Точно
Oha/Çüş/Yuh|No way|C'est quoi ce délire/Oh la vache|Was zur Hölle|Qué locura|Офигеть
""";
}
