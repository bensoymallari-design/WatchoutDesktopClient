using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Watchout.Core;

namespace Watchout.Desktop.Views;

public sealed class UserGuideWindow : Window
{
    public UserGuideWindow()
    {
        Title = $"User Guide — {Brand.Name} {Brand.Version}";
        Width = 720;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(17, 17, 17));
        Foreground = new SolidColorBrush(Color.FromRgb(232, 230, 227));
        Content = new ScrollViewer
        {
            Padding = new Thickness(28),
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                LineHeight = 22,
                Text =
                    "WatchMe maps the WATCHOUT 7.8 Producer workflow onto a native Windows app. Pull origin/main (or this branch) to get it — missing a menu usually means the laptop is still on an older build.\n\n" +
                    "Startup\n" +
                    "Launch shows a splash that names each engine and starts it: folders/settings, the 60 Hz show controller, WASAPI audio, D3D11/DXVA video, attached screens, NDI Runtime, HDMI/SDI capture cards, ffmpeg. Welcome opens after that boot, so Play is not the first time those drivers wake up. Help → About lists which steps came up. Producer’s lower-right tab opens on Devices (screens, capture, audio), not Layers. Next to Devices / Layers / Log is Switches — an H9-style panel: HDMI/NDI input cards with ON/OFF, STAGE 1 / STAGE 2 screen tiles, orange LED lamps. Click a lamp to put that input on a Stage; click it again (or OFF) to take the cue off Stage. The strip above those tabs is live CPU, RAM, and GPU. Green is fine. Amber RAM means close browsers — it is not a sign this laptop cannot run one 8-bit H.264 4K. Amber RAM-only Tight no longer floods the Log (that looked like the wall went black because of RAM). H.264 DXVA frames stay on the GPU so a long PLAY should not fill RAM. NDI and capture still copy pixels. Red is actually full. Output going black is a WatchMe decoder or compositor bug, not Intel UHD being too weak. If Play has no picture and the Log has no “Output black —” line, look at boot: “Initializing video engine — HRESULT E_INVALIDARG” means the compositor never started (WatchMe now retries with an explicit D3D feature-level list and drops the empty wall HWND that was covering Play). A GPU/screenshot error no longer closes WatchMe; during PLAY a failed compositor stays off so the wall keeps one Media Foundation decode. Look in the Log for “Output black —” or “Output stuck —”.\n\n" +
                    "Stage and Output\n" +
                    "Cues bind to displays by position on the canvas, not a DisplayId field. Output is any extended OS screen (Win+P Extend): HDMI, DisplayPort, USB-C, HDMI-to-C, DVI, or a USB adapter. A USB-C dongle often shows up as DisplayPort or USB-C — that is the wall, even when Windows made it the main display. The built-in panel stays the producer. Duplicate mode is one screen; Extend lists each port. Esc closes Output. If the TV is off, the cue still runs on the laptop clock; when you turn the TV on, Output snaps back to that playhead (HDMI handshake can still take a couple of seconds). A D3D11 compositor decodes each H.264 file once (Media Foundation / DXVA DXGI textures) and draws the wall from that GPU surface — not an RGB32 RAM copy. While Output is live, Stage shows that same layer stack (one decode). If the compositor is off, Output keeps the only DXVA MediaElement and Stage grabs an ffmpeg still at the playhead (not a second 4K HWND — that froze Intel UHD and blacked the wall and the cue). Each cue on Stage keeps a gold title bar with the clip name so it is readable when the picture is black. Display 1 is a small corner label so it does not cover the picture. Drag the clip itself — Edit cues grabs the media, not the display title strip. Select the cue and press Fit cue (or Properties → Fit cue to display) so the whole picture sits on Display 1 without cropping. Drag or resize the cue on Stage and Properties X/Y/Width/Height follow. Type Width/Height in Properties for a custom size. Output fills the HDMI/DP screen in the Windows mode pixels. An NVIDIA custom resolution (3160×2160) that you apply in Windows Display on the second monitor is copied onto Stage as 3160×2160 — not the controller EDID. Find screens, then Assign screens or Use size. A 3840 Stage cue used to look zoomed when the wall HWND was smaller (150% DPI or a 1080/1440 mode) — the swap now matches that window and contain-fits the display. Log: Output wall … · Stage display … · cue …. Snap on Stage uses a small magnet for drag/resize; dropping a clip onto a display still uses the larger magnet. If Output stays black after you delete the MP4 cue and load it again, that is this file decoder (not NDI/capture): NV12 GPU open with no picture now falls back to RGB32. Prefer 8-bit H.264 MP4; Dolby Vision / HEVC HDR often will not decode. The Log names the cause: “Output black — …” (opening / no picture / decode failed / no cue) or “Output stuck — …” (last frame frozen, or holding while the next MP4 opens).\n\n" +
                    "Wall still black after closing or uninstalling WatchMe\n" +
                    "Output is a topmost window on that HDMI, DisplayPort, or USB-C screen. If DXVA hangs, Windows uninstall can remove files while WatchMe.exe is still covering the wall. Press Esc, or Task Manager → End task WatchMe. The next installer force-kills WatchMe.exe and re-applies Windows Extend. If Win+P Duplicate/Extend still shows a black wall, the GPU link is stuck — reboot once, then unplug that cable for 10 seconds. Help → Reset wall displays does the same restore.\n\n" +
                    "Blind edit\n" +
                    "Edit → Blind Edit freezes Output on a snapshot. Producer Stage, timeline, and playhead stay live. Ctrl+T Take to Output reclones the show (including playheads) onto the wall. Uncheck Blind Edit to follow Producer again.\n\n" +
                    "Key / Fill\n" +
                    "Select a Display → Properties → Role Fill or Key, channel 1–4. Stage labels KEY n. Use a second Windows screen for the key output. This does not build a 10-bit SDI keyer.\n\n" +
                    "Group\n" +
                    "Select two or more cues → Assets → Group. Ungroup restores children. Cue Sets remain a lighter enable/disable grouping.\n\n" +
                    "Import WATCHOUT 6\n" +
                    "File → Import WATCHOUT 6. Native .watchme.json opens as-is. Other JSON/XML/zip is mapped best-effort (displays, cues, media names). Binary .watch from Dataton is not decoded — export JSON or rebuild media in WatchMe.\n\n" +
                    "Wake on LAN\n" +
                    "Select a Display, set the Runner MAC in Properties, then Output → Wake Display Node. Sends a UDP magic packet. The PC must allow WOL in firmware.\n\n" +
                    "Media versions\n" +
                    "WatchMe converts clips DXVA cannot play (HEVC, AV1, VP9, ProRes, 10-bit / HDR, above 60 fps) to an 8-bit H.264 version automatically and switches Play to it; the Log says when it starts and finishes. Select a clip → Assets → Create H.264 version. ffmpeg writes a new MP4 and stores it as a revision. Switch revisions in Properties without rebuilding cues. Watch folder (Preferences) auto-imports new files.\n\n" +
                    "Color / GPU / HDR\n" +
                    "Show color space and 10-bit HDR are encode tags (Rec.709 / Rec.2020 / HLG / PQ). WatchMe’s WPF window is 8-bit. Pin WatchMe.exe to the discrete GPU in Windows Graphics settings.\n\n" +
                    "ST 2110 and NMOS\n" +
                    "Live → Import ST 2110 SDP, or set an IS-04 query registry and Refresh NMOS. Senders become ST 2110 assets. Essence still needs a 2110-capable NIC or ffmpeg RTP path on the machine.\n\n" +
                    "HAP, Notch LC, WAV, LTC\n" +
                    "Import of a file video (HandBrake MP4, YouTube yt-dlp) plays the original 8-bit H.264. WatchMe does not encode HAP in the background — that used CPU/RAM during Play and aborted on this PC (ffmpeg Unrecognized option chunks). If D3D11 is off, Output keeps the only DXVA decode and Stage is a software preview (not a second 4K MediaElement). Assets → Encode HAP is optional for a clip already in the list. Notch LC / ProRes still transcode to H.264. WAV files can declare up to 65535 channels; WatchMe downmixes wide files to stereo for playback. Export LTC WAV from the timeline playhead; ChaseLtc follows SMPTE time. Win+Shift+S / Print Screen used to close WatchMe when GPU memory was full — that error is caught and Play continues.\n\n" +
                    "Access and playback nodes\n" +
                    "Preferences PIN locks launch. Ping the Runner/WATCHPAX-style node at /watchme/health. Wake-on-LAN uses the MAC on that node.",
            },
        };
    }

    public static void ShowDialog(Window? owner)
    {
        var win = new UserGuideWindow();
        if (owner is not null) win.Owner = owner;
        win.ShowDialog();
    }
}
