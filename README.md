<p align="center"><img src="docs/splash.jpg" alt="PagerView: FLEX and POCSAG pager decoder for Windows and RTL-SDR"></p>

<h1 align="center"><img src="docs/icon.png" width="40" alt="" align="top"> PagerView</h1>

<p align="center">
<a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/YYC-CDN/PagerView?label=latest" alt="Latest release"></a>
<a href="../../releases"><img src="https://img.shields.io/github/downloads/YYC-CDN/PagerView/total?label=downloads" alt="Total downloads"></a>
<a href="LICENSE"><img src="https://img.shields.io/github/license/YYC-CDN/PagerView" alt="License: GPL-3.0"></a>
<img src="https://img.shields.io/badge/Windows-x64-0078D6?logo=windows&logoColor=white" alt="Windows x64">
</p>

**A FLEX and POCSAG pager decoder for Windows that runs straight off an RTL-SDR.**
No SDR#, no virtual audio cable, no PDW chain, no install. Plug in the dongle, type a frequency, press Start.

PagerView is built around FLEX. I'm a long-time PDW (and WinFlex before that) user who wanted a single,
modern program for watching pager traffic, with the favorites and ignore rules PDW users already know.
It decodes POCSAG too (512, 1200 and 2400 bit/s).

**New in 0.10.14:**
- **More clean pages from weak FLEX signals.** An extra weak-signal decoding pass recovers more FLEX text, especially FLEX 3200/4, without changing gain, Bias-T or bandwidth.
- **Favorites and alerts that behave.** Save keeps the rules editor open, and the favorite chime plays only for a favorite you can actually see.
- **Clearer messages and help.** Long sender-cut pages get a gentle hint, and Getting Started explains `[...]`, `???` and repaired words in plain English.
- **Better diagnostics.** Per-minute channel health lines, timestamped skipped-block entries, and a cleaner repeat now replaces a damaged copy.
- **Small interface fixes.** The dongle selector stays visible, waterfall labels and channel-marker tooltips are clearer, and reconnects show "Dongle back at ...".

**New in 0.10.13:**
- **Whole messages, even when the last piece is late.** PagerView keeps an unfinished message for up to two hours and fills in the same row when the missing piece arrives.
- **Text favorites stay matched.** Rules check the whole joined message, so a word in the first piece still counts when the later piece doesn't repeat it.
- **Older split messages are repaired in History.** Search history and the Favorites report show them as one message.

**New in 0.10.12:**
- **Strong signals handled for you.** When a dongle overloads, PagerView turns its gain down until it's out of the red.
- **Whole pages by email.** No more 160-character cut. Text addresses get the page alone, and email gets the full details.
- **FCC Search from Statistics.** Right-click any frequency to look it up.

**New in 0.10.11:**
- **Phone and tablet view.** Watch live pages on an iPhone, iPad or Android over your home Wi-Fi. Scan a QR code and you're in, with nothing to install.
- **Better FLEX decoding.** PagerView now uses FLEX's own hidden checksums to repair damaged text pages, and to stop trusting guesses that don't add up.
- **FCC Search, front and centre.** Find out who owns a paging frequency, where it transmits from and whether the license is still alive, straight from the FCC's own database. It now has its own button on the main window.

![PagerView's phone and tablet view on an iPad and a phone (sample pages)](docs/img/phone-view.jpg)

![PagerView decoding with the waterfall turned off, so the screen is all messages (names, numbers and capcodes blurred)](docs/img/messages-only.jpg)

## Screenshots

PagerView with two dongles. Names, phone numbers and capcodes are blurred. Click any picture to see it full size.

<table>
  <tr>
    <td width="50%" align="center"><a href="docs/img/messages-only.jpg"><img src="docs/img/messages-only.jpg" alt="Waterfall off, messages only"></a><br><b>Waterfall off</b>: just the messages</td>
    <td width="50%" align="center"><a href="docs/img/theme-dark.jpg"><img src="docs/img/theme-dark.jpg" alt="Dark theme"></a><br><b>Dark</b> theme with the combined waterfall</td>
  </tr>
  <tr>
    <td width="50%" align="center"><a href="docs/img/theme-windows95.jpg"><img src="docs/img/theme-windows95.jpg" alt="Windows 95 theme"></a><br><b>Windows 95</b> theme</td>
    <td width="50%" align="center"><a href="docs/img/theme-vista.jpg"><img src="docs/img/theme-vista.jpg" alt="Vista theme"></a><br><b>Vista</b> theme</td>
  </tr>
  <tr>
    <td width="50%" align="center"><a href="docs/img/page-window.jpg"><img src="docs/img/page-window.jpg" alt="Page window with a tidied email page"></a><br><b>Page window</b>: email pages tidied up</td>
    <td width="50%" align="center"><a href="docs/img/page-window-rule.jpg"><img src="docs/img/page-window-rule.jpg" alt="Page window showing the matched favorite rule"></a><br><b>Page window</b>: shows which favorite rule matched</td>
  </tr>
  <tr>
    <td width="50%" align="center"><a href="docs/img/touch-waterfall.jpg"><img src="docs/img/touch-waterfall.jpg" alt="Touch mode"></a><br><b>Touch mode</b>: carrier and message only</td>
    <td width="50%" align="center"><a href="docs/img/touch-hidden.jpg"><img src="docs/img/touch-hidden.jpg" alt="Touch mode, Hidden tab"></a><br><b>Touch mode</b>, Hidden tab (shows why each page was hidden)</td>
  </tr>
  <tr>
    <td width="50%" align="center"><a href="docs/img/settings.jpg"><img src="docs/img/settings.jpg" alt="Settings window"></a><br><b>Settings</b> window (changes apply straight away)</td>
    <td width="50%"></td>
  </tr>
</table>

Each RTL-SDR covers about 2 MHz; the combined waterfall shows them side by side.

---

## Features

### Phone and tablet view: your pages on an iPhone, iPad or Android (new in 0.10.11)
- **Your pages on any phone, iPad or other PC at home.** Open **Phone / Tablet** on the menu bar and scan the QR code with the camera. There's no app to install: it opens in the browser.
- **Live:** new pages appear within a couple of seconds and glow briefly. On a tablet in landscape, Favorites are on the left and All pages on the right. On a phone they're two tabs.
- **Tap a page** to read all of it with its capcode and frequency. Links in pages can be tapped, and a search box filters what's on screen.
- **Add to Home Screen** (Safari: Share > Add to Home Screen) opens it full screen like an app. An old iPad on a stand makes a fine pager display.
- **Private:** it's read-only and only works on your home network while PagerView is running. The link carries a private key, so others on the Wi-Fi can't just browse to it, and **Make a new link** shuts out old links.

### Better FLEX decoding (new in 0.10.11)
- **Damaged text pages repaired with FLEX's own checksums.** Every FLEX text page carries a checksum for each fragment and one for the whole message. When up to 4 words arrive damaged, PagerView tries the nearest likely corrections and keeps the one combination that makes the checksums add up. If no single fix fits, it doesn't guess.
- **Fewer wrong letters:** soft-decision guesses that fail the checksum are shown as damaged instead of being trusted.
- **Results:** on real recordings, damaged text pages fell by about 15% with no clean page made worse. In a noisy synthetic test, clean pages rose by up to 39% and wrong ones fell by 39%.
- **Long pages joined:** parts that arrive about a minute apart are put back together.
- **See it working:** Statistics shows a Text clean column per frequency, counting clean, repaired and still-damaged text pages.

### FCC Search
- **Who's on that frequency?** FCC Search (menu bar, Ctrl+Shift+F) searches every US paging license: Part 22 paging plus 929-930 MHz private carrier paging, about 70,000 transmitter records.
- **Search the way you think:** one frequency (929.6625), everything starting with a number (931.4), a range (929-932), a callsign, or part of a company or town name (Spok, Portland). Your past searches are remembered in the search box.
- **Today's carrier, not just the name on the paper:** the FCC keeps old company names on licenses (Arch Wireless, Metrocall, PageNet). The Carrier column shows who runs it now (Spok, American Messaging), and searching "Spok" finds them all.
- **See the whole story:** licensee, transmitter site and address, state, ERP, antenna height, expiry date and license status. Active licenses show in green; cancelled, expired and terminated ones are dimmed, so a dead listing on a tower-finder website doesn't send you chasing a transmitter that's been off for years.
- **Closest first:** type your latitude and longitude, or press **Find me** to use Windows location, and results show the distance in miles, nearest at the top. Filter by state, and hide dead licenses with one tick.
- **One click to the map:** right-click a license > **Show on AntennaSearch** opens antennasearch.com's map right at that transmitter site. (Help > AntennaSearch.com opens the site itself.)
- **Straight into your list:** double-click a result (or Add to saved frequencies) and it's saved with a ready-made name like "Licensee City Callsign".
- **Stay current:** "Update FCC data..." downloads the FCC's latest weekly files (about 90 MB, with a progress bar) and keeps a compact searchable copy on your PC. Searches then work offline.
- **Your saved list knows too:** Radio > Channels to decode shows a License column (Active in green, dead dimmed) for any saved frequency whose name holds a callsign, and can hide the dead ones.

### Radio
- **Talks directly to RTL-SDR dongles** (RTL-SDR Blog V3/V4, Nooelec and other RTL2832U sticks). The rtl-sdr-blog driver DLL is included.
- **Decodes several channels at once from one dongle.** Any channels within about 2 MHz of each other are decoded in parallel, each on its own processor core, so one SDR covers them all. A CPU meter in the status bar shows how much room is left for more. Each channel's marker turns green when it locks. Pick them under Radio > Channels to decode (Ctrl+K).
- **Decode everything in the window.** One tick (Radio menu) and PagerView also listens on every 12.5 kHz channel each dongle covers, about 130 per dongle, and shows pages from any that come alive. Find paging channels you didn't know about; Statistics shows which are busiest. A shared front end slices the whole band in one step, so this costs about as much CPU as a handful of channels used to.
- **More than one dongle for wider coverage.** Channels spread over more than 2 MHz? Plug in more RTL-SDRs and tick them under Radio > Dongles... PagerView splits your channels across them automatically, starts only the dongles it needs, and puts every page in the same list. Each dongle keeps its own gain, PPM and Bias-T, and the box beside Channels... names each dongle by its serial number.
- **Combined waterfall.** With several dongles, the waterfall and spectrum show everything they cover side by side in one wide picture (about 2 MHz per dongle). Zoom in anywhere and click to tune. Turn it off under View > Waterfall to see one dongle at a time.
- **Echo filter.** A strong channel spills into the channels next to it. PagerView checks where each signal really sits inside its channel and drops the copies, so pages show under the right frequency.
- **Tune anywhere.** Clicks snap to the 12.5 kHz FLEX grid; hold **Shift** to tune freely in 100 Hz steps, or **double-click** a signal to centre on it, for stations that sit between grid channels.
- **FLEX** at 1600, 3200 and 6400 bit/s with short and long (9-digit) addresses and multi-part alpha pages, plus **POCSAG** 512/1200/2400 (Radio > Also decode POCSAG, on by default).
- **Waterfall and spectrum** with an SDR#-style draggable tuning line, zoom, floor and range sliders (View > Waterfall). F9 hides the whole waterfall when you only want the pages. On a touchscreen, pinch to zoom and drag a finger to pan.
- **SDR#-style frequency display**: click the top half of a digit to step it up, the bottom half to step it down. Ctrl+G to type a frequency.
- **Channels to decode** (Ctrl+K): tick what to decode, Tick all / Untick all, Ctrl/Shift-click or Ctrl+A to pick many and Delete to remove them in one go, double-click a name to rename it.
- Gain slider and auto gain, signal and ADC level bars side by side, Bias-T (switches live, like SDR#), PPM correction, and saved frequencies with names.
- **Receiver recovery.** If a dongle stops sending data (a stuck USB port, a power dip on a hub) or gets stuck sending garbage, PagerView restarts it by itself and logs it to `dongle-log.txt`; if a replug is needed, it tells you.
- **Never freezes on a bad USB hub.** Dongles are found and opened in the background, and the Start button shows what it's waiting on ("Finding dongles... 3s", "Opening dongle 1 of 2"), so a slow or faulty hub can't lock up the window.

### Messages
- **Two panes**: all traffic on top, your favorites underneath (drag the divider to resize). Each list keeps your place while you scroll back through it.
- **Double-click any page** (or press Enter) to read the whole thing, wrapped, with clickable links. It also shows which rule matched the page, with buttons to copy the capcode, add it to favorites, or jump to the rule.
- **One row per page, not per pager**: when the same page goes out to a dozen pagers within 2 minutes, it shows once with "+11" after the capcode. Hover the capcode, or double-click the page, to see them all.
- **Hide the junk** (each one can be switched off under View > Hide pages):
  - numeric-only and tone-only pages
  - damaged pages (uncorrectable errors)
  - unreadable / encrypted-looking pages
  - test and keep-alive pages
  - exact repeats
- **Search history** (View > Search history, Ctrl+H): search every page you've ever logged by words, capcode, frequency and date, open or copy any page, and export the matches to CSV. **Find in the lists** (Ctrl+F, then F3) jumps to a page on screen.
- **Show hidden pages** (View menu) greys them in with the reason, including the exact rule that hid them.
- **Frequency column with names**: turn it on under View > Columns and see your saved names (e.g. "American Messaging") to tell which channel is busiest.
- **Brings back the last 12 hours of pages** when you restart (File menu), favorites included.
- **Title bar shows what is happening**: which channels are decoding, the page count, and, PDW-style, every rejected or duplicate page as it goes by.
- **Statistics** (View > Statistics, Ctrl+T), like PDW's: pages this hour and today per mode and speed, the busiest hour and busiest frequency, a chart of pages per hour, and a table of every frequency heard today, busiest first.
- Message font: Bigger / Smaller and three favourite fonts (Ctrl+Shift+1/2/3), logging to file, and **F12 saves a screenshot** to your desktop.

### Touch mode (new in 0.10.5)
For touchscreen laptops such as a rugged Toughbook. Tap **Touch mode** on the menu bar (after Help); it's always off when PagerView starts.
- A dark, finger-friendly layout: a big Start/Stop, ‹ › buttons that step the frequency 12.5 kHz, tap the frequency to type one in, a Saved frequencies button, wide Signal and ADC bars and the FLEX status.
- A button bar down the right side: Waterfall, Channels, Dongles, Statistics, Rules, Zoom in/out, Newest and Normal view.
- **All / Favorites / Hidden** tabs, and big rows that show just the carrier and the message.
- The normal menus are one tap away behind the ☰ button.
- Finger gestures work in either mode: pinch or drag the waterfall, and drag up or down to scroll the page lists.

### Three looks (View > Theme)
- **Dark**: the SDR#-style charcoal look, easy on the eyes at night.
- **Windows 95**: silver 3D panels, raised buttons, navy highlights and solid black text on grey, for that classic feel.
- **Vista**: a hand-drawn Aero look with a glossy toolbar band, buttons that glow blue under the mouse, a shiny green Start / red Stop pill, glass signal meters with the Vista progress-bar fill, and Explorer-style lists with a rounded pale-blue highlight.

### Favorites and ignore rules (PDW compatible)
- **Imports your PDW `filters.ini`** (Favorites > Import PDW filters.ini...). PagerView keeps its own copy and never changes PDW's file.
- Rules work **the same way as PDW**:
  - The **first rule from the top** that matches a page decides what happens. New rules go at the top; use Move up / Move down to reorder.
  - **Favorite** sends the page to the favorites pane. **Ignore** drops it. **Monitor only** keeps it in the upper list with its label.
  - **Capcode rules** accept `?` wildcards (`12?????`). A 7-digit rule matches short addresses and a 9-digit rule matches long ones, as in PDW. A capcode rule that also has text needs both to match.
  - **Text rules** match anywhere in the page, not case sensitive. `^text` means "page starts with". `word1&word2` needs both words, in that order. Tick **Exact** to require the whole page to be exactly that text.
  - **Colours** from PDW carry over (View > Use rule colours), and you can set one per rule.
- **Rules editor**: hit counts and last-hit times, click any column header to sort (handy for clearing out rules that never hit), Find (Ctrl+F), and duplicate rules marked in yellow with a one-click "Remove duplicates".
- Right-click any page to add its capcode or text as a favorite or ignore rule.
- **Capcode directory** (Favorites menu): name your capcodes, with notes. Names show in the Label column; import and export CSV.
- **Favorites > Use ignore rules** pauses all ignore rules at once, so you can see everything.

### Alerts and reports
- **Favorite sound**: any sound Windows has installed (click one to hear it), a .wav of your own, or a beep when a favorite comes in.
- **One carrier goes quiet**: if one channel stops while the others keep decoding (a carrier's transmitter down), the status bar says so, and it can send an email/text alert, plus another when it's back.
- **Email alerts**: tick Email on any favorite rule and PagerView emails the page through your own mail account (Gmail, Outlook and others; Favorites > Email alerts...). Your password is stored encrypted for your Windows account only, and every send is logged.
- **Tidy email pages**: Google Voice and other email-to-pager pages are shown and sent without their links and footer, so only the message is left (logs keep the raw page).
- **Nothing decoded warning**: if no page at all comes in for 30 minutes while listening (a dead antenna or LNA still gives the dongle noise, so it looks fine), the status bar says so, and it can send an email/text alert, plus another when pages come back. Settings > Alerts.
- **Favorites report** (Ctrl+R): one easy-to-read page of every favorite for today, yesterday, the last 7 or 30 days, or any dates you choose, re-checked against your current rules.

### Portable, and keeps itself up to date
- Nothing is installed in Windows: everything lives in the PagerView folder, and your settings and rules in `%AppData%\PagerView`.
- When a new release is out, PagerView offers Update now / Skip this version / Later. Update now swaps the files in your folder and restarts, keeping your settings and favorites.
- Radio > Start decoding when PagerView opens, if you want it hands-off.

---

## Getting started

1. Download `PagerView-x.y.z-win-x64.zip` from the [Releases](../../releases) page.
2. **Right-click the zip > Extract All.** Don't run it from inside the zip.
3. Plug in your RTL-SDR. If Windows has never used it with SDR software before, install the WinUSB driver once with [Zadig](https://zadig.akeo.ie/).
4. Run `PagerView.exe` from the extracted folder.
5. Press **Start**, then **Channels** to add and tick your pager frequencies (in the US most FLEX is around 929-932 MHz). Don't know them? **FCC Search** lists the paging licenses near you. Watch for the green FLEX sync light.

No installer, and no separate .NET download: everything PagerView needs is in the folder.

**Upgrading:** extract the new zip over your existing PagerView folder. Your settings, saved frequencies and rules live in `%AppData%\PagerView` and are kept.

### Tips
- **Find active channels:** look for bursts on the waterfall and click them, or turn on Radio > Decode everything. RadioReference lists paging frequencies for most areas.
- **Who owns that channel?** Open FCC Search, press Update FCC data once, then type the frequency. Press Find me (or type your coordinates) to see the nearest transmitters first.
- **Several channels at once:** add more channels within about 2 MHz of each other. They're all decoded in parallel.
- **Channels further apart:** add a second (or third) dongle under Radio > Dongles... Use a powered USB hub: each dongle at 2.4 MHz moves about 5 MB/s and draws real power. Dongles that share a serial number can swap places after a replug; give each its own with **Radio > Change a dongle's serial number...**, a step-by-step guide that stops PagerView, checks no other program holds the dongle, backs up and writes the EEPROM, and waits for you to replug it. No extra tools needed.
- **Weak channel?** Try a narrower channel bandwidth (16 kHz) and raise the gain until the ADC bar sits around 20-50%. If it says "ADC overload", lower the gain.
- **Missing a page you expected?** Turn on View > Show hidden pages. Every hidden page then shows the reason, including the exact rule that hid it.

---

## Requirements

- Windows 10 or 11, 64-bit
- One or more RTL2832U-based SDR dongles (RTL-SDR Blog V3/V4 recommended)
- An antenna that does well around 930 MHz

---

## Building from source

The source is in this repository (C#, .NET 8, WinForms).

- `src/PagerScope.Core`: the FLEX and POCSAG decoders, DSP, filters (no UI; builds and tests on any OS)
- `src/PagerScope.App`: the Windows app (PagerView)
- `src/PagerScope.Tools`: a command-line tool with a self-test and WAV decoding

```
dotnet build src/PagerScope.App -c Release -r win-x64
dotnet run --project src/PagerScope.Tools -- selftest
```

See `build/BUILD.txt` for how the release folder is published.

---

## Privacy

PagerView sends an anonymous "app started" count so the developer can see how many people use it.
Each start sends one request to GoatCounter containing only `PagerView <version> started`.
No names, machine details, frequencies, settings, filters, pages, IP addresses or anything else are ever sent.
You can switch it off in Settings > General > Privacy.

PagerView also asks GitHub whether a newer release is out (a few seconds after start, and from Help > Check for updates). That is a plain public lookup that sends nothing about you; turn it off in Settings > General > Updates. FCC Search downloads the FCC's public license files from data.fcc.gov only when you press Update FCC data, and Find me asks Windows for your location on your own PC; neither sends anything about you anywhere. The phone and tablet view, when you turn it on, serves pages only to devices on your own home network that have its private link. Nothing else in PagerView uses the internet.

---

## Be responsible

Pager traffic often includes medical and personal information. Laws about receiving it, and especially
about sharing or acting on it, vary by country and state. Listen for the hobby, keep what you hear to yourself,
and blur capcodes and message text before posting screenshots.

---

## Status and feedback

PagerView is an early, actively developed hobby project, and it is free. Testers are very welcome: if something
breaks or decodes oddly, press **F12** for a screenshot and open an [issue](../../issues) describing what happened.

Built by a radio hobbyist in Canada. 

---

## License

Copyright © 2026 MrBungle. Not the band—me. Though the band powers this project along with heavy crushing riffs that involve being tuned down and Open E.

PagerView is free software: you can redistribute it and/or modify it under the terms of the
[GNU General Public License version 3](LICENSE) (or, at your option, any later version).
In short: you may use, share and change it, but any copy or fork you share must stay open source
under the same license, keep this copyright notice, and say what you changed.
It comes with NO WARRANTY.

PagerView ships `rtlsdr.dll` from the [RTL-SDR Blog drivers](https://github.com/rtlsdrblog/rtl-sdr-blog) (GPL-2.0-or-later).
