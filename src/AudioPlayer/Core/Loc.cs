using System.ComponentModel;

namespace AudioPlayer.Core;

/// <summary>
/// Traduções PT/EN. Na XAML: {Binding [Chave], Source={x:Static c:Loc.I}}.
/// IMPORTANTE: ao acrescentar um texto, acrescentar SEMPRE as duas línguas.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;

    private string _lang = "pt";
    public string Language
    {
        get => _lang;
        set
        {
            var v = value == "en" ? "en" : "pt";
            if (v == _lang) return;
            _lang = v;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        }
    }

    public string this[string key] => T(key);

    public static string T(string key)
    {
        var d = I._lang == "en" ? En : Pt;
        return d.TryGetValue(key, out var s) ? s : Pt.TryGetValue(key, out var p) ? p : key;
    }

    private static readonly Dictionary<string, string> Pt = new()
    {
        // menus
        ["MenuFile"] = "Ficheiro", ["MenuTracks"] = "Faixas", ["MenuHelp"] = "Ajuda",
        ["New"] = "Novo projeto", ["Open"] = "Abrir projeto…", ["Recent"] = "Recentes", ["Save"] = "Guardar",
        ["SaveAs"] = "Guardar como…", ["Exit"] = "Sair",
        ["AddFiles"] = "Adicionar ficheiros…", ["AddFolder"] = "Adicionar pasta…", ["Analyze"] = "Analisar áudio",
        ["SetGenre"] = "Definir género…", ["Remove"] = "Remover", ["Tutorial"] = "Tutorial", ["Shortcuts"] = "Teclas de atalho",
        ["Companion"] = "Companion / controlo remoto", ["OpenLog"] = "Abrir registo (log)", ["About"] = "Sobre",
        ["Settings"] = "Definições", ["AutoMix"] = "Automix", ["Normalize"] = "Normalizar",
        ["Playlists"] = "PLAYLISTS", ["NewPlaylist"] = "Nova playlist", ["RenamePlaylist"] = "Mudar nome da playlist", ["Name"] = "Nome",
        ["PlayNow"] = "Tocar agora", ["Preview"] = "Pré-escuta", ["MoveUp"] = "Mover para cima", ["MoveDown"] = "Mover para baixo",
        ["ShowInFolder"] = "Mostrar na pasta",
        // colunas
        ["ColTitle"] = "Título", ["ColArtist"] = "Artista", ["ColGenre"] = "Género", ["ColDuration"] = "Duração", ["ColGain"] = "Ganho",
        // editor / transporte
        ["Editor"] = "EDITOR", ["Gain"] = "Ganho", ["TrimIn"] = "[ Entrada aqui", ["TrimOut"] = "Saída aqui ]",
        ["AutoTrim"] = "Trim automático", ["ResetTrim"] = "Repor trim", ["NoWaveform"] = "Seleciona uma faixa (a forma de onda aparece depois da análise)",
        ["FadeOut"] = "Fade out", ["Master"] = "Master", ["UpNext"] = "A seguir",
        // download
        ["Download"] = "Descarregar", ["OpenFolder"] = "Abrir pasta de downloads",
        ["UrlHint"] = "Cola um link do YouTube (vídeo ou playlist) e carrega Enter. O áudio vai para a pasta escolhida e para a playlist selecionada.",
        ["DlGettingYtDlp"] = "A instalar yt-dlp (só da primeira vez)…", ["DlGettingFfmpeg"] = "A instalar FFmpeg (só da primeira vez)…",
        ["DlDownloading"] = "A descarregar", ["DlConverting"] = "A converter", ["DlDone"] = "✓ {0} faixa(s) adicionadas a \"{1}\"",
        ["DlCancelled"] = "Cancelado", ["DlError"] = "Erro no download",
        ["DlErrorHint"] = "Experimenta Definições → Downloads → Atualizar yt-dlp (o YouTube muda com frequência).",
        // estado
        ["Untitled"] = "Sem título", ["AskSave"] = "Guardar as alterações ao projeto?", ["ProjectOpened"] = "Projeto aberto",
        ["ProjectMissing"] = "Projeto aberto — {0} ficheiro(s) em falta (⚠)", ["ProjectSaved"] = "Projeto guardado",
        ["ErrOpen"] = "Não foi possível abrir o projeto.", ["ErrSave"] = "Não foi possível guardar o projeto.",
        ["AskDeletePlaylist"] = "Apagar a playlist \"{0}\"?", ["AudioFiles"] = "Ficheiros de áudio",
        ["TracksAdded"] = "{0} faixa(s) adicionadas a \"{1}\"", ["Analyzing"] = "A analisar {0}/{1}: {2}", ["AnalysisDone"] = "Análise concluída",
        ["FileMissing"] = "Ficheiro em falta:", ["ErrLoad"] = "Não foi possível carregar:", ["Paused"] = "Em pausa", ["Stopped"] = "Parado",
        ["FadingOut"] = "Fade out ({0:0.#} s)", ["EndOfPlaylist"] = "Fim da playlist", ["TrackEnded"] = "Faixa terminou",
        ["NoPlayhead"] = "Toca ou pré-escuta a faixa para marcar o trim no ponto atual (ou arrasta as linhas na forma de onda)",
        ["NoPreviewDevice"] = "Escolhe uma saída de pré-escuta em Definições → Áudio", ["Previewing"] = "🎧 Pré-escuta:",
        ["AutoMixOn"] = "Automix ligado", ["AutoMixOff"] = "Automix desligado",
        ["NormalizeOn"] = "Normalização ligada", ["NormalizeOff"] = "Normalização desligada",
        ["DanteFound"] = "Dante detetado e selecionado:", ["ErrOutput"] = "Erro na saída de áudio:",
        ["DeviceDefault"] = "Saída predefinida do Windows",
        ["OutputSwitched"] = "🔈 Saída: {0}",
        ["OutputGoneFallback"] = "⚠ A saída escolhida foi desligada — a tocar em {0}. Volta sozinha quando a voltares a ligar.",
        ["Summary"] = "{0} faixas · {1} · média {2:0.0} LUFS · mín {3:0.0} · máx {4:0.0} · diferença {5:0.0} LU",
        ["SummaryNoAnalysis"] = "{0} faixas · {1} · ainda sem análise",
        ["WarnSpread"] = "⚠ Há {0:0.0} LU de diferença entre faixas — liga \"Normalizar\" para ficarem todas ao mesmo volume.",
        ["WarnSpreadNormOn"] = "Diferença original de {0:0.0} LU — a normalização está a compensar.",
        ["UpdateAvailable"] = "Há uma versão nova do AUDIOPLAYER ({0}). Abrir a página de download?", ["UpToDate"] = "Tens a versão mais recente.",
        ["SetGenrePrompt"] = "Género para {0} faixa(s):", ["WriteTags"] = "Gravar também nas tags do ficheiro", ["Cancel"] = "Cancelar",
        // tutorial
        ["Finish"] = "Começar", ["NextStep"] = "Seguinte ▶", ["TutorialDontShow"] = "Não mostrar ao iniciar",
        ["TutorialHint"] = "Um passeio rápido pelas funções principais. Pode ser aberto a qualquer momento com F1.",
        ["OpenTutorial"] = "Abrir tutorial",
        ["Tut0Title"] = "Bem-vindo ao AUDIOPLAYER",
        ["Tut0Text"] = "Player de áudio para técnicos: playlists com trim, análise de loudness, normalização, automix por género, downloads do YouTube e saída para Dante. Tudo o que é automático pode ser ligado ou desligado.",
        ["Tut1Title"] = "1. Playlists e faixas",
        ["Tut1Text"] = "Arrasta ficheiros ou pastas para a lista (ou Ctrl+I). Cria várias playlists à esquerda. Reordena arrastando as linhas ou com Alt+↑/↓. Arrastar faixas para outra playlist copia-as (com Shift move-as).",
        ["Tut2Title"] = "2. YouTube",
        ["Tut2Text"] = "Cola um link (vídeo ou playlist inteira) na barra do YouTube e carrega Enter. O áudio é guardado na pasta escolhida (📁) e entra na playlist selecionada. Da primeira vez instala o yt-dlp e o FFmpeg automaticamente.",
        ["Tut3Title"] = "3. Análise e volume",
        ["Tut3Text"] = "Cada faixa é analisada: loudness integrada (LUFS, EBU R128), pico, RMS e BPM. Por baixo da lista vês a média da playlist e a diferença entre faixas. Liga \"Normalizar\" (L) para pôr todas ao mesmo volume, sem ultrapassar o pico máximo. Ganho manual por faixa no editor.",
        ["Tut4Title"] = "4. Trim",
        ["Tut4Text"] = "Seleciona uma faixa: no editor arrasta a linha verde (entrada) e a vermelha (saída). Ou, a tocar/pré-escutar, carrega I e O para marcar no ponto atual. \"Trim automático\" corta silêncios do início e do fim. A linha laranja é o ponto de saída sugerido para a mistura.",
        ["Tut5Title"] = "5. Automix",
        ["Tut5Text"] = "Com Automix (A) ligado, no fim de cada faixa entra a próxima com crossfade. Modos: ordem da playlist, mesmo género (com fallback para a mais parecida) ou semelhante (BPM, loudness e género). O ponto de mistura usa a análise para começar quando a música já está a acabar.",
        ["Tut6Title"] = "6. Ao vivo",
        ["Tut6Text"] = "Espaço = play/pausa, Enter = tocar a selecionada, Esc = parar, N = seguinte, F = fade out. Dois decks (A/B) mostram o tempo restante. Sem automix podes escolher parar no fim de cada faixa (ideal para entradas em eventos).",
        ["Tut7Title"] = "7. Saídas e Dante",
        ["Tut7Text"] = "Em Definições → Áudio escolhe a saída. O Dante Virtual Soundcard (ASIO ou WDM), Dante Via e placas Dante são detetados e marcados com 🔷 DANTE. Em ASIO escolhe o par de canais. Podes ter uma saída separada de pré-escuta (auscultadores).",
        ["Tut8Title"] = "8. Companion e projetos",
        ["Tut8Text"] = "Controla tudo pelo Bitfocus Companion por OSC (UDP 9100) ou HTTP (9101) — vê a lista de comandos em Ajuda → Companion. Guarda o projeto (Ctrl+S): playlists, trims, ganhos e análises ficam guardados.",
        // definições
        ["Apply"] = "Aplicar", ["SecGeneral"] = "Geral", ["SecAudio"] = "Áudio / Saídas", ["SecLoudness"] = "Loudness",
        ["SecAutoMix"] = "Automix", ["SecDownloads"] = "Downloads", ["Language"] = "Idioma",
        ["CheckUpdates"] = "Procurar atualizações ao iniciar", ["ShowTutorialStart"] = "Mostrar tutorial ao iniciar",
        ["Output"] = "Saída de áudio (programa)", ["Rescan"] = "Procurar dispositivos outra vez",
        ["PreferDante"] = "Selecionar o Dante automaticamente quando for detetado",
        ["DanteDetected"] = "🔷 Dante detetado: {0}",
        ["DanteNotDetected"] = "Dante não detetado. Instala/abre o Dante Virtual Soundcard (modo ASIO ou WDM) ou o Dante Via e carrega em ⟳.",
        ["AsioChannels"] = "Canais ASIO (par estéreo)", ["AsioChannelsHint"] = "No Dante Virtual Soundcard cada par corresponde a canais de transmissão no Dante Controller.",
        ["SampleRate"] = "Taxa de amostragem", ["SampleRateHint"] = "O Dante usa normalmente 48 kHz — tem de ser igual à do Dante Controller / DVS.",
        ["Latency"] = "Latência / buffer", ["PreviewDevice"] = "Saída de pré-escuta (PFL)", ["PreviewOff"] = "Desligada",
        ["PreviewHint"] = "Ouve a faixa selecionada nos auscultadores sem ir para o ar.",
        ["Limiter"] = "Limitador de segurança no master (-0,3 dBFS)",
        ["NormalizeLong"] = "Normalizar todas as faixas para o mesmo volume",
        ["NormalizeHint"] = "Usa a loudness integrada (LUFS) de cada faixa. O ganho nunca faz passar o pico do valor máximo.",
        ["TargetLufs"] = "Alvo (LUFS)", ["MaxPeak"] = "Pico máximo (dBFS)",
        ["AutoAnalyze"] = "Analisar automaticamente as faixas novas", ["AutoTrimSilence"] = "Cortar silêncios do início/fim ao analisar (não altera trims manuais)",
        ["ErrLufs"] = "Valor de LUFS inválido (ex.: -14).",
        ["AutoMixLong"] = "Automix ligado", ["MixMode"] = "Escolha da próxima faixa",
        ["ModeOrder"] = "Ordem da playlist", ["ModeGenre"] = "Mesmo género", ["ModeSimilar"] = "Semelhante (BPM + loudness + género)",
        ["MixModeHint"] = "O género vem das tags do ficheiro ou é definido por ti (coluna Género ou Ctrl+G). Sem faixas do mesmo género, escolhe a mais parecida.",
        ["Crossfade"] = "Duração do crossfade", ["SmartMix"] = "Pontos de mistura inteligentes",
        ["SmartMixHint"] = "Começa a mistura quando a análise deteta o fim da música (outro / descida de energia) em vez de esperar pelo fim do ficheiro.",
        ["EndAction"] = "Sem automix, no fim de cada faixa:", ["EndStop"] = "Parar (para entradas / cues)", ["EndNext"] = "Tocar a seguinte",
        ["FadeOutTime"] = "Duração do fade out (tecla F)",
        ["DownloadFolder"] = "Pasta de downloads", ["DownloadFormat"] = "Formato",
        ["DownloadHint"] = "Os downloads usam yt-dlp e FFmpeg, instalados automaticamente em %LOCALAPPDATA%\\AudioPlayer\\tools.",
        ["UpdateYtDlp"] = "Atualizar yt-dlp",
        ["CompanionEnable"] = "Ativar controlo remoto (OSC + HTTP)", ["ThisPcIp"] = "IP deste PC:",
        ["CompanionHint"] = "No Companion adiciona uma ligação \"Generic OSC\" (IP deste PC, porta OSC) ou \"Generic HTTP\" (http://IP:porta). O /api/status dá JSON para feedbacks e variáveis.",
        ["KsPlayPause"] = "Play / pausa", ["KsPlaySel"] = "Tocar a faixa selecionada", ["KsStop"] = "Parar tudo", ["KsNext"] = "Faixa seguinte",
        ["KsPrev"] = "Faixa anterior / voltar ao início", ["KsFade"] = "Fade out", ["KsAutoMix"] = "Ligar/desligar automix",
        ["KsNormalize"] = "Ligar/desligar normalização", ["KsTrim"] = "Marcar entrada / saída no ponto atual", ["KsPreview"] = "Pré-escuta",
        ["KsVolume"] = "Volume master", ["KsMove"] = "Mover faixa", ["KsRemove"] = "Remover faixas", ["KsAdd"] = "Adicionar ficheiros",
        ["KsAnalyze"] = "Analisar", ["KsGenre"] = "Definir género", ["KsDownload"] = "Ir para o link do YouTube", ["KsProject"] = "Novo / abrir / guardar projeto",
        ["AboutTagline"] = "Player de áudio para técnicos de som", ["CreatedBy"] = "Criado por",
        ["PartOfShowKit"] = "Faz parte do ShowKit. As atualizações chegam pelo ShowKit ou pelas releases do GitHub.",
        ["CheckUpdatesNow"] = "Procurar atualizações", ["ThirdParty"] = "Componentes de terceiros",
    };

    private static readonly Dictionary<string, string> En = new()
    {
        ["MenuFile"] = "File", ["MenuTracks"] = "Tracks", ["MenuHelp"] = "Help",
        ["New"] = "New project", ["Open"] = "Open project…", ["Recent"] = "Recent", ["Save"] = "Save",
        ["SaveAs"] = "Save as…", ["Exit"] = "Exit",
        ["AddFiles"] = "Add files…", ["AddFolder"] = "Add folder…", ["Analyze"] = "Analyse audio",
        ["SetGenre"] = "Set genre…", ["Remove"] = "Remove", ["Tutorial"] = "Tutorial", ["Shortcuts"] = "Keyboard shortcuts",
        ["Companion"] = "Companion / remote control", ["OpenLog"] = "Open log", ["About"] = "About",
        ["Settings"] = "Settings", ["AutoMix"] = "Automix", ["Normalize"] = "Normalise",
        ["Playlists"] = "PLAYLISTS", ["NewPlaylist"] = "New playlist", ["RenamePlaylist"] = "Rename playlist", ["Name"] = "Name",
        ["PlayNow"] = "Play now", ["Preview"] = "Preview", ["MoveUp"] = "Move up", ["MoveDown"] = "Move down",
        ["ShowInFolder"] = "Show in folder",
        ["ColTitle"] = "Title", ["ColArtist"] = "Artist", ["ColGenre"] = "Genre", ["ColDuration"] = "Length", ["ColGain"] = "Gain",
        ["Editor"] = "EDITOR", ["Gain"] = "Gain", ["TrimIn"] = "[ In here", ["TrimOut"] = "Out here ]",
        ["AutoTrim"] = "Auto trim", ["ResetTrim"] = "Reset trim", ["NoWaveform"] = "Select a track (the waveform appears after analysis)",
        ["FadeOut"] = "Fade out", ["Master"] = "Master", ["UpNext"] = "Up next",
        ["Download"] = "Download", ["OpenFolder"] = "Open downloads folder",
        ["UrlHint"] = "Paste a YouTube link (video or playlist) and press Enter. Audio goes to the chosen folder and into the selected playlist.",
        ["DlGettingYtDlp"] = "Installing yt-dlp (first time only)…", ["DlGettingFfmpeg"] = "Installing FFmpeg (first time only)…",
        ["DlDownloading"] = "Downloading", ["DlConverting"] = "Converting", ["DlDone"] = "✓ {0} track(s) added to \"{1}\"",
        ["DlCancelled"] = "Cancelled", ["DlError"] = "Download error",
        ["DlErrorHint"] = "Try Settings → Downloads → Update yt-dlp (YouTube changes often).",
        ["Untitled"] = "Untitled", ["AskSave"] = "Save changes to the project?", ["ProjectOpened"] = "Project opened",
        ["ProjectMissing"] = "Project opened — {0} missing file(s) (⚠)", ["ProjectSaved"] = "Project saved",
        ["ErrOpen"] = "Could not open the project.", ["ErrSave"] = "Could not save the project.",
        ["AskDeletePlaylist"] = "Delete playlist \"{0}\"?", ["AudioFiles"] = "Audio files",
        ["TracksAdded"] = "{0} track(s) added to \"{1}\"", ["Analyzing"] = "Analysing {0}/{1}: {2}", ["AnalysisDone"] = "Analysis finished",
        ["FileMissing"] = "Missing file:", ["ErrLoad"] = "Could not load:", ["Paused"] = "Paused", ["Stopped"] = "Stopped",
        ["FadingOut"] = "Fading out ({0:0.#} s)", ["EndOfPlaylist"] = "End of playlist", ["TrackEnded"] = "Track ended",
        ["NoPlayhead"] = "Play or preview the track to mark the trim at the current point (or drag the lines on the waveform)",
        ["NoPreviewDevice"] = "Choose a preview output in Settings → Audio", ["Previewing"] = "🎧 Previewing:",
        ["AutoMixOn"] = "Automix on", ["AutoMixOff"] = "Automix off",
        ["NormalizeOn"] = "Normalisation on", ["NormalizeOff"] = "Normalisation off",
        ["DanteFound"] = "Dante detected and selected:", ["ErrOutput"] = "Audio output error:",
        ["DeviceDefault"] = "Windows default output",
        ["OutputSwitched"] = "🔈 Output: {0}",
        ["OutputGoneFallback"] = "⚠ The chosen output was disconnected — playing on {0}. It switches back when you reconnect it.",
        ["Summary"] = "{0} tracks · {1} · average {2:0.0} LUFS · min {3:0.0} · max {4:0.0} · spread {5:0.0} LU",
        ["SummaryNoAnalysis"] = "{0} tracks · {1} · not analysed yet",
        ["WarnSpread"] = "⚠ {0:0.0} LU difference between tracks — turn on \"Normalise\" to play them all at the same level.",
        ["WarnSpreadNormOn"] = "Original spread {0:0.0} LU — normalisation is compensating.",
        ["UpdateAvailable"] = "A new AUDIOPLAYER version is available ({0}). Open the download page?", ["UpToDate"] = "You have the latest version.",
        ["SetGenrePrompt"] = "Genre for {0} track(s):", ["WriteTags"] = "Also write to the file tags", ["Cancel"] = "Cancel",
        ["Finish"] = "Start", ["NextStep"] = "Next ▶", ["TutorialDontShow"] = "Don't show on startup",
        ["TutorialHint"] = "A quick tour of the main features. Open it any time with F1.",
        ["OpenTutorial"] = "Open tutorial",
        ["Tut0Title"] = "Welcome to AUDIOPLAYER",
        ["Tut0Text"] = "An audio player for sound engineers: playlists with trim, loudness analysis, normalisation, genre-based automix, YouTube downloads and Dante output. Every automatic feature can be switched on or off.",
        ["Tut1Title"] = "1. Playlists and tracks",
        ["Tut1Text"] = "Drag files or folders onto the list (or Ctrl+I). Create several playlists on the left. Reorder by dragging rows or with Alt+↑/↓. Dragging tracks onto another playlist copies them (hold Shift to move).",
        ["Tut2Title"] = "2. YouTube",
        ["Tut2Text"] = "Paste a link (video or a whole playlist) into the YouTube bar and press Enter. The audio is saved to the chosen folder (📁) and added to the selected playlist. The first time, yt-dlp and FFmpeg are installed automatically.",
        ["Tut3Title"] = "3. Analysis and level",
        ["Tut3Text"] = "Each track is analysed: integrated loudness (LUFS, EBU R128), peak, RMS and BPM. Below the list you see the playlist average and the spread between tracks. Turn on \"Normalise\" (L) to level them all without exceeding the peak ceiling. Manual gain per track in the editor.",
        ["Tut4Title"] = "4. Trim",
        ["Tut4Text"] = "Select a track: in the editor drag the green line (in) and the red line (out). Or, while playing/previewing, press I and O to mark the current point. \"Auto trim\" removes silence at the start and end. The orange line is the suggested mix-out point.",
        ["Tut5Title"] = "5. Automix",
        ["Tut5Text"] = "With Automix (A) on, the next track crossfades in at the end of each track. Modes: playlist order, same genre (falling back to the most similar) or similar (BPM, loudness and genre). The mix point uses the analysis to start when the song is already ending.",
        ["Tut6Title"] = "6. Live",
        ["Tut6Text"] = "Space = play/pause, Enter = play selected, Esc = stop, N = next, F = fade out. Two decks (A/B) show the remaining time. Without automix you can stop at the end of each track (ideal for walk-ins at events).",
        ["Tut7Title"] = "7. Outputs and Dante",
        ["Tut7Text"] = "In Settings → Audio choose the output. Dante Virtual Soundcard (ASIO or WDM), Dante Via and Dante cards are detected and tagged 🔷 DANTE. With ASIO choose the channel pair. You can have a separate preview output (headphones).",
        ["Tut8Title"] = "8. Companion and projects",
        ["Tut8Text"] = "Control everything from Bitfocus Companion via OSC (UDP 9100) or HTTP (9101) — see Help → Companion for the command list. Save the project (Ctrl+S): playlists, trims, gains and analysis are stored.",
        ["Apply"] = "Apply", ["SecGeneral"] = "General", ["SecAudio"] = "Audio / Outputs", ["SecLoudness"] = "Loudness",
        ["SecAutoMix"] = "Automix", ["SecDownloads"] = "Downloads", ["Language"] = "Language",
        ["CheckUpdates"] = "Check for updates on startup", ["ShowTutorialStart"] = "Show tutorial on startup",
        ["Output"] = "Audio output (programme)", ["Rescan"] = "Rescan devices",
        ["PreferDante"] = "Automatically select Dante when detected",
        ["DanteDetected"] = "🔷 Dante detected: {0}",
        ["DanteNotDetected"] = "Dante not detected. Install/open Dante Virtual Soundcard (ASIO or WDM mode) or Dante Via and press ⟳.",
        ["AsioChannels"] = "ASIO channels (stereo pair)", ["AsioChannelsHint"] = "In Dante Virtual Soundcard each pair maps to transmit channels in Dante Controller.",
        ["SampleRate"] = "Sample rate", ["SampleRateHint"] = "Dante normally runs at 48 kHz — it must match Dante Controller / DVS.",
        ["Latency"] = "Latency / buffer", ["PreviewDevice"] = "Preview output (PFL)", ["PreviewOff"] = "Off",
        ["PreviewHint"] = "Listen to the selected track on headphones without going on air.",
        ["Limiter"] = "Safety limiter on master (-0.3 dBFS)",
        ["NormalizeLong"] = "Normalise all tracks to the same level",
        ["NormalizeHint"] = "Uses each track's integrated loudness (LUFS). Gain never pushes the peak above the ceiling.",
        ["TargetLufs"] = "Target (LUFS)", ["MaxPeak"] = "Peak ceiling (dBFS)",
        ["AutoAnalyze"] = "Analyse new tracks automatically", ["AutoTrimSilence"] = "Trim leading/trailing silence when analysing (keeps manual trims)",
        ["ErrLufs"] = "Invalid LUFS value (e.g. -14).",
        ["AutoMixLong"] = "Automix on", ["MixMode"] = "Next track selection",
        ["ModeOrder"] = "Playlist order", ["ModeGenre"] = "Same genre", ["ModeSimilar"] = "Similar (BPM + loudness + genre)",
        ["MixModeHint"] = "Genre comes from the file tags or is set by you (Genre column or Ctrl+G). If no track shares the genre, the most similar is chosen.",
        ["Crossfade"] = "Crossfade length", ["SmartMix"] = "Smart mix points",
        ["SmartMixHint"] = "Starts the mix when analysis detects the end of the song (outro / energy drop) instead of waiting for the end of the file.",
        ["EndAction"] = "Without automix, at the end of each track:", ["EndStop"] = "Stop (for walk-ins / cues)", ["EndNext"] = "Play the next one",
        ["FadeOutTime"] = "Fade out length (F key)",
        ["DownloadFolder"] = "Downloads folder", ["DownloadFormat"] = "Format",
        ["DownloadHint"] = "Downloads use yt-dlp and FFmpeg, installed automatically in %LOCALAPPDATA%\\AudioPlayer\\tools.",
        ["UpdateYtDlp"] = "Update yt-dlp",
        ["CompanionEnable"] = "Enable remote control (OSC + HTTP)", ["ThisPcIp"] = "This PC's IP:",
        ["CompanionHint"] = "In Companion add a \"Generic OSC\" connection (this PC's IP, OSC port) or \"Generic HTTP\" (http://IP:port). /api/status returns JSON for feedbacks and variables.",
        ["KsPlayPause"] = "Play / pause", ["KsPlaySel"] = "Play selected track", ["KsStop"] = "Stop all", ["KsNext"] = "Next track",
        ["KsPrev"] = "Previous track / back to start", ["KsFade"] = "Fade out", ["KsAutoMix"] = "Toggle automix",
        ["KsNormalize"] = "Toggle normalisation", ["KsTrim"] = "Mark in / out at current point", ["KsPreview"] = "Preview",
        ["KsVolume"] = "Master volume", ["KsMove"] = "Move track", ["KsRemove"] = "Remove tracks", ["KsAdd"] = "Add files",
        ["KsAnalyze"] = "Analyse", ["KsGenre"] = "Set genre", ["KsDownload"] = "Go to YouTube link", ["KsProject"] = "New / open / save project",
        ["AboutTagline"] = "Audio player for sound engineers", ["CreatedBy"] = "Created by",
        ["PartOfShowKit"] = "Part of ShowKit. Updates arrive through ShowKit or GitHub releases.",
        ["CheckUpdatesNow"] = "Check for updates", ["ThirdParty"] = "Third-party components",
    };
}
