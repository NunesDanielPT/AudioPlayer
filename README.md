# AUDIOPLAYER

Player de áudio para técnicos de som, parte do **ShowKit**. Windows 10/11 x64, C# .NET 8 + WPF.

Criado por **Daniel Nunes** · [github.com/NunesDanielPT](https://github.com/NunesDanielPT)

## Funções

- **Playlists** várias por projeto, com arrastar e largar e reordenação. Projeto guardado em `.audioplayer` (JSON) com trims, ganhos, géneros e análises.
- **Trim** por faixa: arrastas a entrada e a saída na forma de onda, ou marcas com `I`/`O` durante a leitura. Há trim automático de silêncios.
- **Análise de áudio**: loudness integrada (EBU R128 / BS.1770-4), pico, RMS, BPM, primeiro e último ponto audível, e o ponto de saída para a mistura (deteção do outro).
- **Média de volume da playlist** (LUFS), com aviso quando a diferença entre faixas passa de 3 LU.
- **Normalização** opcional para um alvo LUFS (-14 / -16 / -18 / -23 / -24 ou personalizado), com limite de pico.
- **Automix** opcional com crossfade de potência constante. Escolhe a próxima faixa por ordem, por mesmo género ou por semelhança (BPM + loudness + género).
- **YouTube**: vídeo ou playlist → MP3/M4A/WAV na pasta que escolheres → entra na playlist selecionada (yt-dlp + FFmpeg, instalados automaticamente).
- **Saídas**: predefinida, WASAPI e ASIO. O **Dante** é detetado (Dante Virtual Soundcard ASIO/WDM, Dante Via, placas Dante) e fica marcado com 🔷 DANTE; pode ser selecionado automaticamente. Em ASIO escolhes o par de canais.
- **Pré-escuta (PFL)** numa saída separada.
- **Bitfocus Companion**: OSC (UDP 9100) e HTTP (TCP 9101), com `/api/status` em JSON para feedbacks.
- Definições com Sobre, tutorial, teclas de atalho, PT/EN, limitador no master, verificação de atualizações e registo em `%LOCALAPPDATA%\AudioPlayer\audioplayer.log`.

## Teclas de atalho

| Tecla | Ação |
|---|---|
| Espaço | Play / pausa |
| Enter | Tocar a selecionada |
| Esc | Parar |
| N · Ctrl+→ / Ctrl+← | Seguinte / anterior |
| F | Fade out |
| A / L | Automix / normalização |
| I / O | Trim de entrada / saída no ponto atual |
| P | Pré-escuta |
| Ctrl+↑/↓ | Volume master |
| Alt+↑/↓ | Mover faixa |
| Ctrl+I / Ctrl+L / Ctrl+G / Ctrl+D | Adicionar / analisar / género / link YouTube |
| Ctrl+N / O / S / Shift+S | Projeto |
| F1 / F2 / Ctrl+, | Tutorial / mudar nome da playlist / definições |

## Companion

OSC: `/audioplayer/play|pause|toggle|stop|next|prev|fade [s]|automix [0|1]|normalize [0|1]|volume [0-1.5]|track [n]|playlist [n]|seek [s]`

HTTP: `GET http://IP:9101/api/<comando>?value=…` e `GET /api/status`.

## Compilar

```
dotnet build src/AudioPlayer/AudioPlayer.csproj -c Release
```

O GitHub Actions (`.github/workflows/build.yml`) compila, publica self-contained e gera o instalador Inno Setup. Uma tag `vX.Y.Z` cria a release, que é o que o ShowKit e a verificação de atualizações vão buscar.
