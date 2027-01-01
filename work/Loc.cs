using System;
using System.Collections.Generic;

namespace CanliCeviri;

public static class Loc
{
	private static string _lang = "en";

	public static string Current
	{
		get => _lang;
		set
		{
			string v = (value ?? "en").Trim().ToLowerInvariant();
			_lang = (v == "tr" || v == "fr") ? v : "en";
		}
	}

	private static readonly Dictionary<string, (string En, string Tr, string Fr)> Table = new Dictionary<string, (string, string, string)>
	{
		["primary"] = ("Default output only","Yalnızca varsayılan çıkış","Sortie par défaut uniquement"),
		["checking_audio"] = ("Checking audio…","Ses kontrol ediliyor…","Vérification du son…"),
		["vocal_focus"] = ("Vocal focus · Stereo music","Vokali öne çıkar · Stereo müzik","Priorité à la voix · Musique stéréo"),
		["vocal_tip"] = ("Reduces sounds panned to the sides. Turn off for voices on the left or right.","Yanlardan gelen sesleri azaltır. Vokal soldan veya sağdan geliyorsa kapat.","Atténue les côtés. Désactivez si la voix est à gauche ou à droite."),
		["whisper_boost"] = ("Quiet & whispered speech boost","Kısık ses ve fısıltı güçlendirme","Boost voix faibles et chuchotements"),
		["whisper_tip"] = ("Lifts quiet or whispered voices cleanly (+24 dB) without pumping silence.","Kısık ve fısıltılı konuşmaları sessizliği bozmadan netleştirir (+24 dB).","Rehausse les voix faibles ou chuchotées (+24 dB) sans bruit de fond."),
		["chk_slang"] = ("Street slang, accents & natural grammar (FR/EN)","Sokak dili, şive ve doğal dil bilgisi (FR/EN)","Argot, accents et grammaire naturelle (FR/EN)"),
		["slang_tip"] = ("Understands French verlan/argot/Québécois and English UK/US/AAVE/Scottish/Australian styles.","Fransızca verlan/argo/Québécois ve İngilizce UK/US/AAVE/İskoç/Avustralya şivelerini algılar.","Comprend le verlan/argot/québécois et l'anglais UK/US/AAVE/écossais/australien."),
		["audio_ok"] = ("Audio detected","Ses algılandı","Son détecté"),
		["audio_quiet"] = ("No audio yet · Start playback","Ses yok · Bir şey oynat","Pas de son · Lancez la lecture"),
		["audio_waiting"] = ("Waiting for the app to open","Uygulamanın açılması bekleniyor","En attente de l’application"),
		["audio_missing"] = ("No audio · Check the selected output","Ses yok · Seçili çıkışı kontrol et","Pas de son · Vérifiez la sortie"),
		["missing_output"] = ("Output unavailable · Choose another source","Çıkış yok · Başka bir kaynak seç","Sortie indisponible · Changez de source"),
		["audio_unavailable"] = ("App audio unavailable · Try system audio","Uygulama sesi alınamadı · Sistem sesini dene","Application indisponible · Essayez le son système"),
		["audio_only"] = ("Audio detected · No clear speech yet","Ses algılandı · Henüz net konuşma yok","Son détecté · Aucune parole claire"),
		["audio_tip"] = ("This meter checks the selected source locally. Play a spoken passage to test it.","Bu gösterge seçili kaynağı yerel olarak ölçer. Denemek için konuşma içeren bir kayıt oynat.","Le niveau est mesuré localement. Lancez une voix pour vérifier la source."),
		["rate_limit"] = ("Request limit reached","İstek sınırına ulaşıldı","Limite de requêtes atteinte"),
		["probe_button"]=("Test speech","Konuşmayı test et","Tester la voix"),
		["probe_note"]=("Sends a short built-in English sample to the selected engine. API fees may apply.","Seçili motora kısa bir İngilizce örnek gönderir. API ücreti doğabilir.","Envoie un court extrait anglais au moteur choisi. Frais API possibles."),
		["probe_none"]=("No speech recognized","Örnekte konuşma tanınmadı","Aucune parole reconnue"),
		["probe_check"]=("Unexpected transcript","Metin örnekle uyuşmadı","Transcription inattendue"),
		["probe_en"]=("For the English test, choose a different target language.","İngilizce test için farklı bir hedef dil seç.","Sélectionnez une autre langue cible pour le test anglais."),
		["probe_voice"]=("Speech","Konuşma","Voix"),
		["probe_duration"]=("Audio sample","Ses örneği","Extrait"),
		["probe_tail"]=("Final result after playback","Örnek bittikten sonra sonuç","Résultat après lecture"),
		["probe_first"]=("First translation after text","Metinden ilk çeviriye","Du texte à la traduction"),
		["probe_instant"]=("During playback","Oynatma sırasında","Pendant la lecture"),
		["lag_label"]=("Translation","Çeviri","Traduction"),
		["probe_trans"]=("Translation","Çeviri","Traduction"),
		["free_missing"]=("No matching Windows speech recognizer. Install a speech pack or choose a cloud engine.","Uyumlu Windows konuşma tanıyıcısı bulunamadı. Dil paketi yükle veya bulut motoru seç.","Aucun moteur vocal Windows compatible. Installez un module vocal ou choisissez un moteur en ligne."),
		["audio_link"] = ("Check the service connection in Settings → API Keys.","Ayarlar → API Anahtarları bölümünden servis bağlantısını kontrol et.","Vérifiez la connexion dans Paramètres → Clés API."),
		["audio_hint"] = ("Play a video or podcast. For a song, select the language of the vocals.","Bir video veya podcast oynat. Şarkı için vokalin dilini seç.","Lancez une vidéo ou un podcast. Pour une chanson, sélectionnez la langue des paroles."),
		["audio_pause"] = ("Audio paused","Ses duraklatıldı","Son en pause"),
		["dns_error"] = ("Speech service unreachable · Check internet or DNS","Konuşma servisine ulaşılamıyor · İnterneti veya DNS’i kontrol et","Service vocal inaccessible · Vérifiez Internet ou le DNS"),
		["cloud_error"] = ("Speech service offline · Retrying","Konuşma servisine bağlanılamadı · Yeniden deneniyor","Service vocal inaccessible · Nouvel essai"),
		["asr_wait"] = ("Waiting for recognition","Konuşma tanıma bekleniyor","En attente de reconnaissance"),
		["translating"] = ("Speech detected · Translating","Konuşma algılandı · Çevriliyor","Parole détectée · Traduction"),
		["bad_model"] = ("Deepgram rejected this language or model (400)", "Deepgram bu dili veya modeli reddetti (400)", "Langue ou modèle refusé par Deepgram (400)"),
		["invalid_key"] = ("Key rejected", "Anahtar reddedildi", "Clé refusée"),
		["missing_key"] = ("API key missing", "API anahtarı eksik", "Clé API manquante"),
		["retrying"] = ("Reconnecting", "Yeniden bağlanıyor", "Reconnexion"),
		["no_speech"] = ("Install the Windows speech pack for this language", "Bu dil için Windows konuşma paketini yükleyin", "Installez le module vocal Windows pour cette langue"),
		["no_response"] = ("No response", "Yanıt yok", "Aucune réponse"),
		["win_settings_title"] = ("SweetVoice", "SweetVoice", "SweetVoice"),
		["header_title"] = ("SweetVoice", "SweetVoice", "SweetVoice"),
		["header_sub"] = ("Real-Time Voice Translation", "Gerçek Zamanlı Ses Çevirisi", "Traduction vocale en direct"),
		["tip_close"] = ("Close", "Kapat", "Fermer"),
		["tip_swap"] = ("Swap languages", "Dilleri değiştir", "Inverser les langues"),

		["lbl_menu_lang"] = ("Menu Language", "Menü Dili", "Langue du menu"),
		["lbl_source_lang"] = ("THEY SPEAK", "KONUŞULAN DİL", "LANGUE PARLÉE"),
		["lbl_target_lang"] = ("TRANSLATE TO", "ÇEVİRİ DİLİ", "TRADUIRE EN"),
		["lbl_audio_source"] = ("AUDIO SOURCE", "SES KAYNAĞI", "SOURCE AUDIO"),
		["tip_refresh_audio"] = ("Refresh active apps & devices", "Açık uygulamaları ve cihazları yenile", "Actualiser les apps et appareils"),

		["engine_auto_title"] = ("Auto · Best Engine", "Otomatik · En İyi Motor", "Auto · Meilleur moteur"),
		["engine_manual_title"] = ("Manual Engine", "Manuel Motor", "Moteur manuel"),
		["engine_active_prefix"] = ("Selected ·", "Seçili ·", "Sélection ·"),
		["btn_api_keys"] = ("Pro / Cloud Speed Boost (Optional)", "Pro / Bulut Hız Artışı (İsteğe Bağlı)", "Boost Cloud Pro (Optionnel)"),
		["lbl_zero_api_badge"] = ("No API key needed · Built-in AI ready", "API anahtarı gerekmez · Dahili AI hazır", "Sans clé API · IA intégrée prête"),
		["lbl_custom_names"] = ("CUSTOM NAMES & TERMS", "ÖZEL İSİMLER / SÖZLÜK", "NOMS ET TERMES"),
		["custom_names_tip"] = ("Comma-separated names or terms (e.g. Lucas, Enzo, Karim) to recognize accurately and preserve in translations.", "Virgülle ayrılmış özel isimler veya terimler (ör. Lucas, Enzo, Karim). Doğru tanınır ve çeviride bozulmaz.", "Noms ou termes séparés par des virgules (ex. Lucas, Enzo, Karim) à préserver."),
		["lbl_small_model"] = ("High-accuracy model (small-q5_1, ~190 MB)", "Yüksek doğruluklu model (small-q5_1, ~190 MB)", "Modèle haute précision (small-q5_1, ~190 Mo)"),
		["btn_dl_small"] = ("Download", "İndir", "Télécharger"),
		["lbl_small_ready"] = ("Small model ready", "Yüksek doğruluk modeli hazır", "Modèle Small prêt"),
		["lbl_small_downloading"] = ("Downloading small model…", "Model indiriliyor…", "Téléchargement du modèle…"),
		["chk_use_small"] = ("Use high-accuracy model", "Yüksek doğruluklu modeli kullan", "Utiliser le modèle Small"),
		["eco"] = ("Low GPU usage · final captions only","Düşük GPU kullanımı · yalnızca son altyazı","GPU réduit · sous-titres définitifs"),
		["offline_whisper"] = ("Choose a downloaded Whisper model.","İndirilmiş bir Whisper modeli seç.","Choisissez un modèle Whisper téléchargé."),
		["offline_error"] = ("Check Ollama and Gemma 3","Ollama ve Gemma 3’ü kontrol et","Vérifiez Ollama et Gemma 3"),
		["offline"] = ("Offline translation · CPU","Çevrimdışı çeviri · CPU","Traduction hors ligne · CPU"),
		["offline_hint"] = ("Start Ollama and download Gemma 3 (4B, ~3.3 GB) once. Keep this window open. Without the model only saved terms and built-in phrases work. Use a downloaded Whisper model.", "Önce Ollama’yı açıp Gemma 3’ü (4B, ~3,3 GB) indir. İndirme sırasında bu pencereyi açık tut. Model olmadan yalnızca sözlük ve hazır kalıplar çalışır. İndirilmiş bir Whisper modeli seç.", "Lancez Ollama et téléchargez Gemma 3 (4B, ~3,3 Go). Gardez cette fenêtre ouverte. Sans modèle, seuls les termes et expressions intégrées fonctionnent. Sélectionnez un modèle Whisper installé."),
		["pull"] = ("Download Gemma 3","Gemma 3 indir","Télécharger Gemma 3"),
		["cancel_pull"] = ("Cancel","İptal","Annuler"),
		["pull_error"] = ("Check Ollama and network","Ollama ve ağı kontrol et","Vérifiez Ollama et le réseau"),
		["terms"] = ("Personal dictionary","Kişisel sözlük","Dictionnaire personnel"),
		["terms_hint"] = ("One translation per line. Example  [fr>tr] ça roule = yolunda", "Her satıra bir çeviri yaz. Örnek  [tr>fr] sesim geliyor mu = tu m’entends ?", "Une traduction par ligne. Exemple  [tr>fr] kanka = frérot"),
		["upd_check"] = ("Check for updates", "Güncellemeleri kontrol et", "Vérifier les mises à jour"),
		["upd_checking"] = ("Checking…", "Kontrol ediliyor…", "Vérification…"),
		["upd_current"] = ("You’re up to date.", "En son sürümü kullanıyorsun.", "Version à jour."),
		["upd_error"] = ("Couldn’t check. Try again.", "Kontrol edilemedi. Tekrar dene.", "Échec. Réessayez."),
		["upd_available"] = ("New version available: {0}", "Yeni sürüm mevcut: {0}", "Nouvelle version : {0}"),
		["upd_btn"] = ("Update", "Güncelle", "Mettre à jour"),
		["upd_downloading"] = ("Updating {0}%", "İndiriliyor %{0}", "Téléchargement {0}%"),
		["upd_failed"] = ("Update failed. Retry.", "Güncelleme başarısız. Tekrar dene.", "Échec. Réessayez."),
		["lbl_theme_preset"] = ("THEME PRESET", "TEMA", "THÈME"),
		["theme_carbon"] = ("Carbon", "Karbon", "Carbone"),
		["theme_cinema"] = ("Cinema Glass", "Sinema Cam", "Verre Cinéma"),
		["theme_contrast"] = ("High Contrast", "Yüksek Kontrast", "Contraste élevé"),
		["lbl_line_order"] = ("Show translation on top", "Çeviriyi üstte göster", "Traduction en haut"),
		["mode_feed"] = ("Feed Mode", "Akış Modu", "Mode Fil"),
		["mode_cinema"] = ("Cinema Mode", "Sinema Modu", "Mode Cinéma"),
		["tip_display_mode"] = ("Switch Feed / Cinema minimal mode", "Akış / Sinema minimal modunu değiştir", "Basculer mode Fil / Cinéma"),
		["tip_audio_pill"] = ("Quick audio source switch", "Hızlı ses kaynağı seçimi", "Changer la source audio"),
		["tip_more"] = ("More actions", "Diğer seçenekler", "Plus d’options"),
		["tip_speaker_rename"] = ("Click to rename speaker", "Konuşmacı adını değiştirmek için tıkla", "Cliquer pour renommer"),
		["speaker_rename_prompt"] = ("Rename speaker", "Konuşmacı adı", "Renommer"),
		["history_search_hint"] = ("Search transcript…", "Geçmişte ara…", "Rechercher…"),
		["src_mic"] = ("Microphone", "Mikrofon", "Microphone"),
		["tip_copy_row"] = ("Click to copy · Right-click for options", "Kopyalamak için tıkla · Sağ tık: seçenekler", "Cliquer pour copier"),
		["copy_orig"] = ("Copy original", "Orijinali kopyala", "Copier l’original"),
		["copy_tr"] = ("Copy translation", "Çeviriyi kopyala", "Copier la traduction"),
		["copy_both"] = ("Copy both", "İkisini kopyala", "Copier les deux"),
		["row_copied"] = ("Copied", "Kopyalandı", "Copié"),
		["universal_en_note"] = ("Also recognize English words (+EN)", "İngilizceyi de birlikte algıla (+EN)", "Détecter aussi l’anglais (+EN)"),
		// v5.0 Studio UI, Dual Channel, Dictionary, Quick Reply, AI Notes
		["nav_audio"] = ("Live & Audio", "Canlı & Ses", "Audio & Langues"),
		["nav_appearance"] = ("Appearance", "Görünüm", "Apparence"),
		["nav_engines"] = ("Engines & AI", "Motorlar & AI", "Moteurs & IA"),
		["nav_vocab"] = ("Vocabulary", "Kelime Defteri", "Vocabulaire"),
		["chk_dual_mic"] = ("Also capture my microphone (two-way conversation)", "Mikrofonumu da dinle (karşılıklı sohbet)", "Capturer aussi mon micro (double canal)"),
		["dual_mic_tip"] = ("Records both the selected app/system audio and your microphone simultaneously, labeling your speech as You.", "Seçili uygulama/sistem sesiyle birlikte kendi mikrofonunu da dinler ve konuşmanı Ben olarak işaretler.", "Capture simultanément le son système/app et votre micro."),
		["speaker_you"] = ("You", "Ben", "Moi"),
		["src_dual_tag"] = ("+ Mic", "+ Mikrofon", "+ Micro"),
		["tip_reply"] = ("Quick reply translator (type to translate & copy)", "Hızlı yanıt çevirici (yaz, çevir ve kopyala)", "Réponse rapide traduite"),
		["reply_placeholder"] = ("Type a reply in {0} and press Enter…", "{0} yanıt yaz ve Enter'a bas…", "Tapez en {0} puis Entrée…"),
		["reply_copied"] = ("Copied reply", "Yanıt kopyalandı", "Réponse copiée"),
		["btn_summarize"] = ("Summarize", "Özetle", "Résumer"),
		["summary_loading"] = ("Summarizing session…", "Görüşme özetleniyor…", "Résumé en cours…"),
		["summary_empty"] = ("No transcript lines yet.", "Henüz konuşma kaydı yok.", "Aucune transcription."),
		["summary_title"] = ("MEETING BRIEF", "GÖRÜŞME ÖZETİ", "RÉSUMÉ"),
		["btn_copy_prompt"] = ("Copy for AI", "AI için Kopyala", "Copier prompt IA"),
		["word_looking_up"] = ("Translating…", "Çevriliyor…", "Traduction…"),
		["btn_save_word"] = ("Save word", "Kaydet", "Enregistrer"),
		["word_saved"] = ("Saved", "Kaydedildi", "Enregistré"),
		["vocab_empty"] = ("Click any word in original subtitles to look it up and save it here.", "Orijinal altyazıda herhangi bir kelimeye tıkla, anlamını gör ve buraya kaydet.", "Cliquez sur un mot des sous-titres originaux pour l'enregistrer ici."),
		["btn_export_anki"] = ("Export Anki (.csv)", "Anki Dışa Aktar (.csv)", "Exporter Anki (.csv)"),
		["lbl_preview"] = ("LIVE PREVIEW", "CANLI ÖNİZLEME", "APERÇU"),
		["lbl_display_mode"] = ("OVERLAY LAYOUT", "ALTYAZI MODU", "MODE D'AFFICHAGE"),
		["lbl_engine_mode"] = ("ENGINE PRIORITY", "MOTOR SEÇİMİ", "PRIORITÉ DU MOTEUR"),
		["mode_auto"] = ("Auto (Best Available — Recommended)", "Otomatik (En İyisini Seç — Önerilen)", "Auto (Meilleur disponible — Recommandé)"),

		["mode_free"] = ("Local Whisper AI (no key)", "Yerel Whisper AI (anahtarsız)", "Whisper AI local (sans clé)"),
		["whisper_downloading"] = ("Preparing built-in AI voice model…", "Dahili AI ses modeli hazırlanıyor…", "Préparation du modèle vocal intégré…"),
		["whisper_loading"] = ("Starting built-in AI voice model…", "Dahili AI ses modeli başlatılıyor…", "Démarrage du modèle vocal intégré…"),
		["whisper_ready"] = ("Whisper AI · Built-in", "Whisper AI · Dahili", "Whisper AI · Intégré"),
		["whisper_dl_err"] = ("Built-in Whisper AI failed to start", "Dahili Whisper AI başlatılamadı", "Échec du démarrage de Whisper AI intégré"),
		["tip_paste"] = ("Paste from clipboard", "Panodan yapıştır", "Coller depuis le presse-papiers"),
		["lbl_key_dg"] = ("Deepgram", "Deepgram", "Deepgram"),
		["lbl_key_groq"] = ("Groq (Free AI)", "Groq (Ücretsiz AI)", "Groq (IA Gratuite)"),
		["lbl_key_deepl"] = ("DeepL (Free)", "DeepL (Ücretsiz)", "DeepL (Gratuit)"),
		["lbl_key_soniox"] = ("Soniox", "Soniox", "Soniox"),
		["lbl_key_gemini"] = ("Gemini", "Gemini", "Gemini"),
		["api_hint"] = (
			"Zero setup: Built-in Whisper AI is embedded inside this exe (no .NET, no downloads, no API key needed). Cloud keys below are optional.",
			"Kurulum gerekmez: Dahili Whisper AI bu .exe içine gömülüdür (.NET, indirme veya API anahtarı istemez). Aşağıdaki bulut anahtarları isteğe bağlıdır.",
			"Aucune installation : Whisper AI est intégré dans cet .exe (sans .NET, sans téléchargement, sans clé API). Les clés cloud sont facultatives."
		),
		["settings_read"] = ("Settings could not be read. Saving is disabled to preserve your file.", "Ayarlar okunamadı. Dosyanızı korumak için kaydetme devre dışı.", "Lecture des paramètres impossible. Enregistrement désactivé pour protéger le fichier."),
		["mt_error"] = ("Translation unavailable", "Çeviri kullanılamıyor", "Traduction indisponible"),

		["lbl_opacity"] = ("OPACITY", "OPAKLIK", "OPACITÉ"),
		["lbl_font_size"] = ("TEXT SIZE", "YAZI BOYUTU", "TAILLE"),
		["chk_show_orig"] = ("Show original spoken text", "Orijinal konuşmayı göster", "Afficher le texte original"),
		["chk_show_prev"] = ("Show previous line", "Önceki satırları göster", "Afficher la ligne précédente"),
		["chk_ask_startup"] = ("Show setup on startup", "Açılışta ayar penceresini göster", "Afficher au démarrage"),

		["footer_hotkeys"] = ("F8 Hide · F9 Pause · F10 Lock", "F8 Gizle · F9 Duraklat · F10 Kilit", "F8 Masquer · F9 Pause · F10 Verrou"),
		["btn_test"] = ("Test connection", "Bağlantıyı test et", "Tester la connexion"),
		["btn_start"] = ("Start Subtitles", "Başlat", "Démarrer"),
		["btn_save"] = ("Save & Apply", "Kaydet", "Enregistrer"),
		["testing_conn"] = ("Testing connection & translation speed…", "Bağlantı ve çeviri hızı test ediliyor…", "Test de connexion et de latence…"),
		["test_err"] = ("ERR", "HATA", "ERR"),

		// Overlay
		["win_overlay_title"] = ("SweetVoice", "SweetVoice", "SweetVoice"),
		["listening_placeholder"] = ("Listening for speech…", "Konuşma dinleniyor…", "En attente de parole…"),
		["status_paused"] = ("Paused · Press F9 to resume", "Duraklatıldı · Devam için F9", "En pause · F9 pour reprendre"),
		["status_paused_short"] = ("Paused", "Duraklatıldı", "En pause"),
		["badge_locked"] = ("LOCKED · F10", "KİLİTLİ · F10", "VERROUILLÉ · F10"),
		["src_system"] = ("System", "Sistem", "Système"),
		["src_all_system"] = ("All system audio · All outputs", "Tüm sistem sesi · Tüm çıkışlar", "Son système · Toutes les sorties"),
		["src_app_prefix"] = ("[App Only]", "[Sadece Uygulama]", "[App uniquement]"),
		["src_active_tag"] = ("[Audio Active]", "[Ses Aktif]", "[Audio actif]"),
		["src_output_prefix"] = ("Output:", "Çıkış:", "Sortie :"),
		["eng_free"] = ("Whisper AI (Built-in)", "Whisper AI (Dahili)", "Whisper AI (Intégré)"),
		["history_title"] = ("LIVE TRANSCRIPT", "CANLI GEÇMİŞ", "HISTORIQUE"),
		["history_unit"] = ("lines", "satır", "lignes"),
		["btn_copy"] = ("Copy", "Kopyala", "Copier"),
		["btn_copied"] = ("Copied", "Kopyalandı", "Copié"),
		["btn_save_txt"] = ("Save (.txt)", "Kaydet (.txt)", "Exporter (.txt)"),
		["btn_clear"] = ("Clear", "Temizle", "Effacer"),
		["btn_jump_latest"] = ("Jump to latest", "En sona git", "Derniers messages"),
		["save_txt_filter"] = ("Text File (*.txt)|*.txt", "Metin Dosyası (*.txt)|*.txt", "Fichier texte (*.txt)|*.txt"),
		["tag_live"] = ("LIVE", "CANLI", "DIRECT"),

		// Overlay tooltips
		["tip_lang_pill"] = ("Quick language switch (EN / FR / TR) or Settings", "Hızlı dil seçimi (FR / TR / EN) veya Ayarlar", "Changement rapide (FR / TR / EN) ou Paramètres"),
		["tip_orig"] = ("Show / Hide original spoken text", "Orijinal konuşmayı göster / gizle", "Afficher / Masquer l'original"),
		["tip_history"] = ("Open / Close transcript history", "Geçmişi aç / kapat", "Ouvrir / Fermer l'historique"),
		["tip_font_down"] = ("Smaller text", "Yazıyı küçült", "Réduire"),
		["tip_font_up"] = ("Larger text", "Yazıyı büyüt", "Agrandir"),
		["tip_lock"] = ("Click-through lock (F10)", "Tıklama kilidi (F10)", "Verrouillage clics (F10)"),
		["tip_pause"] = ("Pause / Resume (F9)", "Duraklat / Devam et (F9)", "Pause / Reprendre (F9)"),
		["tip_settings"] = ("Settings", "Ayarlar", "Paramètres"),
		["tip_minimize"] = ("Hide to tray (F8)", "Gizle (F8)", "Masquer (F8)"),
		["tip_exit"] = ("Exit", "Çıkış", "Quitter"),

		// Quick language menu on Overlay
		["src_listening_to"] = ("Listening to ", "Dinleniyor: ", "Écoute de "),
		["src_reattached"] = ("Reconnected to ", "Yeniden bağlandı: ", "Reconnecté à "),
		["quick_auto_tr"] = ("Auto → Turkish", "Otomatik → Türkçe", "Auto → Turc"),
		["quick_fr_tr"] = ("French → Turkish", "Fransızca → Türkçe", "Français → Turc"),
		["quick_en_tr"] = ("English → Turkish", "İngilizce → Türkçe", "Anglais → Turc"),
		["quick_de_tr"] = ("German → Turkish", "Almanca → Türkçe", "Allemand → Turc"),
		["quick_es_tr"] = ("Spanish → Turkish", "İspanyolca → Türkçe", "Espagnol → Turc"),
		["quick_tr_en"] = ("Turkish → English", "Türkçe → İngilizce", "Turc → Anglais"),
		["quick_tr_fr"] = ("Turkish → French", "Türkçe → Fransızca", "Turc → Français"),
		["quick_fr_en"] = ("French → English", "Fransızca → İngilizce", "Français → Anglais"),
		["quick_en_fr"] = ("English → French", "İngilizce → Fransızca", "Anglais → Français"),
		["quick_open_settings"] = ("Settings…", "Ayarlar…", "Paramètres…"),

		// Tray menu
		["tray_tooltip"] = ("SweetVoice (F8 Hide · F9 Pause · F10 Lock)", "SweetVoice (F8 Gizle · F9 Duraklat · F10 Kilit)", "SweetVoice (F8 · F9 · F10)"),
		["tray_show"] = ("Show / Hide Overlay (F8)", "Altyazıyı Göster / Gizle (F8)", "Afficher / Masquer (F8)"),
		["tray_lock"] = ("Toggle Click-Through (F10)", "Tıklama Kilidi (F10)", "Verrouillage clics (F10)"),
		["tray_pause"] = ("Pause / Resume (F9)", "Duraklat / Devam Et (F9)", "Pause / Reprendre (F9)"),
		["tray_settings"] = ("Settings…", "Ayarlar…", "Paramètres…"),
		["tray_exit"] = ("Exit", "Çıkış", "Quitter"),
		["audio_error_prefix"] = ("Audio error: ", "Ses hatası: ", "Erreur audio : "),
		["dg_err_missing"] = ("Deepgram API key missing", "Deepgram API anahtarı eksik", "Clé API Deepgram manquante"),
		["dg_err_conn"] = ("Connection error: ", "Bağlantı hatası: ", "Erreur de connexion : "),
		["dg_err_unreach"] = ("Deepgram unreachable", "Deepgram erişilemedi", "Deepgram inaccessible"),

		// v2 GPU, Models, Stitching & Glass Blur
		["lbl_gpu_accel"] = ("GPU acceleration (Vulkan · NVIDIA/AMD/Intel)", "GPU hızlandırma (Vulkan · NVIDIA/AMD/Intel)", "Accélération GPU (Vulkan · NVIDIA/AMD/Intel)"),
		["lbl_sentence_stitch"] = ("Smart sentence stitching (merge pauses)", "Akıllı cümle birleştirme (yarım cümleleri bağla)", "Fusion intelligente des phrases"),
		["lbl_glass_blur"] = ("Windows 11 real glass blur (Acrylic)", "Windows 11 gerçek cam bulanıklığı (Acrylic)", "Flou verre Windows 11 (Acrylic)"),
		["lbl_model_tier"] = ("LOCAL WHISPER AI MODEL", "YEREL WHISPER AI MODELİ", "MODÈLE WHISPER IA LOCAL"),

		["model_base_desc"] = ("Fast · Base (57 MB)", "Hızlı · Base (57 MB)", "Rapide · Base (57 Mo)"),
		["model_small_desc"] = ("Balanced · Small (~157 MB compressed)", "Dengeli · Small (~157 MB sıkıştırılmış)", "Équilibré · Small (~157 Mo compressé)"),
		["model_turbo_desc"] = ("Ultra · Large v3 Turbo (~473 MB GPU)", "Ultra · Large v3 Turbo (~473 MB GPU)", "Ultra · Large v3 Turbo (~473 Mo GPU)"),
		["btn_delete_model"] = ("Delete", "Sil", "Supprimer"),
		["btn_use_model"] = ("Use", "Kullan", "Utiliser"),
		["model_active"] = ("Active", "Aktif", "Actif"),
		["model_builtin"] = ("Built-in", "Gömülü", "Intégré"),
		["preset_menu"] = ("Quick Presets", "Hızlı Profiller", "Profils rapides"),
		["preset_gaming"] = ("Gaming / Discord (Cinema + Vocal Focus)", "Oyun / Discord (Sinema + Vokal Odak)", "Jeu / Discord (Cinéma + Focus vocal)"),
		["preset_media"] = ("YouTube / Media (Feed + Glass Blur)", "YouTube / Video (Akış + Cam Efekti)", "YouTube / Vidéo (Flux + Verre)"),
		["preset_meeting"] = ("Meeting / Call (Dual-Mic + Notes)", "Toplantı / Görüşme (Çift Kanal + Notlar)", "Réunion / Appel (Double micro + Notes)")
	};

	public static string Get(string key)
	{
		if (Table.TryGetValue(key, out var entry))
		{
			return _lang switch
			{
				"tr" => entry.Tr,
				"fr" => entry.Fr,
				_ => entry.En
			};
		}
		return key;
	}

	public static string LangName(string? iso)
	{
		string s = (iso ?? "").Trim().ToLowerInvariant();
		if (s is "en+fr" or "enfr-fast") s = "fr";
		return _lang switch
		{
			"tr" => s switch
			{
				"auto" => "Otomatik Algıla",
				"fr" => "Fransızca",
				"tr" => "Türkçe",
				"en" => "İngilizce",
				"de" => "Almanca",
				"es" => "İspanyolca",
				"ru" => "Rusça",
				"it" => "İtalyanca",
				"pt" => "Portekizce",
				"nl" => "Felemenkçe",
				"pl" => "Lehçe",
				"sv" => "İsveççe",
				"ro" => "Rumence",
				"hi" => "Hintçe",
				"ja" => "Japonca",
				"ko" => "Korece",
				"ar" => "Arapça",
				_ => iso ?? ""
			},
			"fr" => s switch
			{
				"auto" => "Détection auto",
				"fr" => "Français",
				"tr" => "Turc",
				"en" => "Anglais",
				"de" => "Allemand",
				"es" => "Espagnol",
				"ru" => "Russe",
				"it" => "Italien",
				"pt" => "Portugais",
				"nl" => "Néerlandais",
				"pl" => "Polonais",
				"sv" => "Suédois",
				"ro" => "Roumain",
				"hi" => "Hindi",
				"ja" => "Japonais",
				"ko" => "Coréen",
				"ar" => "Arabe",
				_ => iso ?? ""
			},
			_ => s switch
			{
				"auto" => "Auto Detect",
				"fr" => "French",
				"tr" => "Turkish",
				"en" => "English",
				"de" => "German",
				"es" => "Spanish",
				"ru" => "Russian",
				"it" => "Italian",
				"pt" => "Portuguese",
				"nl" => "Dutch",
				"pl" => "Polish",
				"sv" => "Swedish",
				"ro" => "Romanian",
				"hi" => "Hindi",
				"ja" => "Japanese",
				"ko" => "Korean",
				"ar" => "Arabic",
				_ => iso ?? ""
			}
		};
	}
}
