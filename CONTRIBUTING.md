# Contributing to Total Disk Test

Thank you for your interest. Bug reports, test results from your hardware, ideas and pull requests are all welcome. The project is maintained by Petr Mlejnek, who reviews contributions and decides what gets merged.

Issues and pull requests can be written in English or Czech.

## Reporting a problem

There are three forms under **Issues → New issue**: a bug report, a report of tested hardware (how a disk, enclosure or adapter worked, which grows [docs/tested-hardware.md](docs/tested-hardware.md)) and a translation correction. Security problems are reported privately: see [SECURITY.md](SECURITY.md).

Open an issue and include:

- what you did and what happened, and what you expected instead
- the report from **Save report…** for the disk in question (remove the serial number if you prefer)
- how the disk is connected (SATA, NVMe, USB dock or enclosure and which one)
- your Windows version

Reports from hardware that [docs/tested-hardware.md](docs/tested-hardware.md) lists as missing or only partly tried are especially useful, also when everything works.

## Proposing a change

1. For anything larger than a small fix, open an issue first and describe the idea, so nobody builds something that will not be merged.
2. Fork the repository, make the change on a branch, and open a pull request against `main`.
3. In the pull request say what you changed, why, and how you tested it (which disks, or a test image file).

By submitting a contribution you agree that it is licensed under the project's [MIT license](LICENSE).

## Building

No development tools are needed. `build.cmd` uses the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) and produces two files from the same source:

- `TotalDiskTest.exe`, built for .NET Framework 4.x (Windows 10 and 11)
- `TotalDiskTest-Win7.exe`, built for .NET Framework 3.5, which Windows 7 has built in. This build needs the .NET Framework 3.5 files on the build computer (the Windows feature ".NET Framework 3.5"); without them it is skipped, and an older copy of the file is removed so that it is not mistaken for the new build.

That compiler only understands **C# 5**. These newer features do not compile: string interpolation (`$"..."`), `?.`, `nameof`, expression-bodied members, `out var`, auto-property initializers. Please keep it that way, so that anyone can build the tool on a plain Windows installation.

Other ground rules:

- **One exe, no dependencies.** No NuGet packages, no extra DLLs, no installer.
- **Any processor.** Both files are built with `/platform:anycpu`, so each runs as a 64-bit program on 64-bit Windows and as a 32-bit one on 32-bit Windows. Do not assume the size of a pointer.
- **The source must also compile for .NET Framework 3.5**, Windows Forms. That rules out, among others, `IntPtr.Add` (use `Native.Add`), `Stopwatch.Restart` (use `Native.Restart`), `CultureInfo.DefaultThreadCurrentCulture` (use `L.Apply`), `System.Collections.Concurrent` and `Control.DeviceDpi`.
- The build must finish without errors and without new warnings.

## Source layout

| File | Contents |
|---|---|
| `src/Program.cs` | Entry point, command-line options, text report |
| `src/MainForm.cs` | Main window and its logic |
| `src/Controls.cs` | Tiles, charts, block map, write-test confirmation dialog |
| `src/Disks.cs` | Finding disks and reading their properties |
| `src/Smart.cs` | Reading SMART (ATA, USB bridges, NVMe) and working out the disk status |
| `src/SurfaceTest.cs` | Read and write test engine |
| `src/Usb.cs` | Detecting the speed of the USB connection |
| `src/SpeedJudge.cs` | Deciding whether a test runs as fast as the disk can go, and why not |
| `src/Native.cs` | Windows API declarations, number formatting, colours |
| `src/Lang.cs` | Program name, language selection and loading of translations |
| `lang/` | Translations (`.po` files) and the template with all texts (`TotalDiskTest.pot`) |
| `tools/LangTool.cs`, `tools/make-lang.cmd` | Extracts the texts from the program and checks the translations |
| `app.ico` | The program's icon, see [Icon](#icon) |
| `tools/` | Making the README screenshots and the icon; not part of the program, see [README screenshots](#readme-screenshots) and [Icon](#icon) |

## Texts and languages

- Every text the user sees is written as a pair: `L.T("česky", "English")`. Always provide both.
- SMART attribute names are written as `Český název (English Name)`. In every language but Czech only the part in parentheses is shown.
- The program name lives in one place: `App.Name` in `src/Lang.cs`. The version (`App.Version`), the author and the project's addresses are next to it. The version is shown in the window title, in the bottom line of the window, in reports and in the file's properties. Raise it in the commit that prepares a release, and tag the release `v` plus that number, for example `v1.0.0`.
- The program must never connect to the internet by itself: no automatic update check, no telemetry. The links in the bottom line only hand an address to the default browser when the user clicks them.
- The address for voluntary contributions is `App.Donate`, next to the version; the repository's Sponsor button takes it from `.github/FUNDING.yml`. It stays a plain link: no pop-ups, no reminders, nothing locked behind a payment, and it is never shown together with a test result. Contributions made through it go to the maintainer.
- Existing code comments are in Czech. New comments may be in English or Czech.
- Other languages are translations of the English text and need no change to the code: see [Translations](#translations) below.

## Translations

Czech and English live in the source code, as the pairs described above. Every other language is a translation of the English texts in a gettext `.po` file in the `lang` folder: `lang\de.po`, `lang\pt-br.po` and so on. `build.cmd` puts all of them inside the exe. Most of these translations were made by machine and have not been reviewed by a native speaker, so corrections are very welcome.

To correct or add a language:

1. Take `lang\<code>.po` of the language you want to correct. For a new language, copy `lang\TotalDiskTest.pot` to `lang\<code>.po` (the code is the usual one: `de`, `fr`, `pt-br`…) and fill in `Language` and `X-Native-Name` (the name of the language in that language) in the header. Any gettext editor such as Poedit can open the file; so can a text editor.
2. Translate the `msgstr` lines. The `#. cs:` comment shows the Czech text and `#:` the place in the code, which helps with short texts.
3. Try it without building: put the file into a folder named `lang` next to `TotalDiskTest.exe` and start the program. A file there adds a language or replaces the built-in translation of the same code.
4. Run `tools\make-lang.cmd` (after `build.cmd`). It rewrites the template from the current program and reports what is missing or unusable in each translation.

Rules the program depends on:

- Placeholders such as `{0}` must stay exactly as they are. A translation whose placeholders differ from the English text is ignored and the English text is shown.
- Many texts are pieces that the program joins with a number or a name between them, for example `"Disk load: "` + value + `" %   (read "`. Keep a piece a piece, with the value in the same position. Spaces you write at the start or end of a text are kept, so a piece may begin differently when your language needs it (with punctuation instead of a space, for example). Where you write none, the program adds the spaces of the English text, because a space at the end of a line is easily lost.
- Do not translate names and units: Total Disk Test, SMART, TRIM, NVMe, USB, MB/s and the like.
- A text with no translation is shown in English, so an unfinished file is still usable.

When you change or add a text in the source, the other languages show the English text until someone translates it; `tools\make-lang.cmd` lists such texts as missing. Keep both arguments of `L.T` plain text constants (the tool reads them from the compiled program and stops when it finds one that is not), and prefer whole sentences with placeholders to sentences glued from pieces.

## Testing safely

**Never try out write-test changes on a disk that holds data.** Use a test image file instead. The program treats it like a disk, and no administrator rights are needed:

```powershell
$f = [IO.File]::Create("$PWD\test.img"); $f.SetLength(512MB); $f.Close()
```

```powershell
.\TotalDiskTest.exe --noelevate --image test.img
```

Development options:

| Option | What it does |
|---|---|
| `--noelevate` | Does not ask for administrator rights |
| `--image <file>` | Adds a file as a test "disk" |
| `--ssd` | Treats the test image as an SSD (random data, read-back comparison) |
| `--flash` | Treats the test image as a flash drive: read-back comparison, small quick samples, a slow-block limit that follows the medium |
| `--simfake <MiB>` | Pretends that the "disk" really holds only that many MiB, like a counterfeit flash drive: writes past that point land on the start of the disk again. Use with `--flash` or `--ssd` and a full write test to see the false-capacity result |
| `--simfakedrop` | With `--simfake`: writes past the real capacity are discarded instead |
| `--simulate` | Injects artificial errors and slow blocks, to see how they are displayed |
| `--fakeusb2` | Pretends that USB disks run at USB 2.0 speed, to see the warning |
| `--nocache` | Pretends that the disk has its write cache turned off, to see the note |
| `--simneighbour` | Pretends that another disk in the same enclosure is working, to see the note under the speed |
| `--simspeed <MB/s>` | Pretends that every piece of the test ran at this speed |
| `--simref <MB/s>` | Pretends that the read speed measured before a full write test was this (at the start of the disk) |
| `--simempty <ms>[,<ms>]` | Pretends that the disk answers for empty places, and for places with data, in the given times, to see how a read test judges empty space |
| `--simmaxreq <kB>` | Makes every request longer than this fail, like a very old disk that cannot handle large requests |
| `--simcyl <kB>`, `--simtrack <kB>` | Imitate a disk without LBA that writes only on the cylinder its heads are on; the values are the size of a cylinder and of a track |
| `--throttle <ms>` | Slows the test down |
| `--slowms <ms>` | Sets how long one piece may take before it counts as slow (default 500). `--slowms 0` makes every piece slow, which shows how the tests behave on a failing disk: the quick test ends early, the full test shows its advice |
| `--simdrop <p1,p2,…>` | Pretends that the disk disconnects at the given places, in percent of its capacity (for example `--simdrop 30,60`). The "disk" returns after a second, and the test finds it again and checks its contents exactly as it would after a real disconnection. Nothing is really disconnected, so this is safe with a read test on a real disk. |
| `--simdroptwice` | With `--simdrop`: the disk drops out again when the place is retried, so the place ends as bad |
| `--simdropgone` | With `--simdrop`: the disk does not return, so the test ends after the wait |
| `--returnwait <s>` | Sets how long a test waits for a disconnected disk to return (default 60) |
| `--autoretest` | With `--autostart`: when the test finishes with slow or bad blocks, retests them right away, as the **Retest slow and bad blocks** button would. A write retest started this way skips the confirmation dialog, like `--autostart write` does. |
| `--simretest` | With `--simulate` and `--autoretest`: the made-up errors appear in the retest too, so the same places fail again. Without it the retest runs clean. |
| `--disk <N>` | Preselects disk N |
| `--tab <N>` | Opens tab N (0 = surface test, 1 = SMART, 2 = log) |
| `--screen <WxH>` | Makes the window behave as if the screen were only W by H pixels (for example `--screen 1024x738`), to check the layout for a small monitor |
| `--autostart read\|write\|both` | Starts a test right after launch |
| `--full` | Uses the full test instead of the quick one with `--autostart` |
| `--erase-serial <S/N>` | Allows an automatically started write test on a real disk, only if its serial number matches. Without it, `--autostart write` refuses to touch a real disk. |
| `--shot <file.png>` | Saves a screenshot of the window after `--shotdelay <ms>` (default 4000) |
| `--doneshot <file.png>` | Saves a screenshot and a report when the test finishes |
| `--exit`, `--exitdone` | Closes the program after the screenshot, or when the test finishes |
| `--switchlang` | Switches the language after the delay, to test switching while running |

Options that change how a test runs or what it finds (`--ssd`, `--flash`, `--fakeusb2`, `--nocache`, `--throttle`, `--slowms` and everything starting with `--sim`) are named in the log at the start of the run, so a report made with them cannot pass for a normal one.

## README screenshots

The pictures in the README show made-up example data: a failing hard disk and a worn-out SSD, both named "Demo …" so that nobody takes them for a real product. They are made by `tools/DemoShot.cs`. It opens the real program window on a small temporary file, puts the example data into the window and saves a picture of it. It reads and writes no disk, and it is not part of `TotalDiskTest.exe`.

After a change that alters the look of the window, run `tools\make-screenshots.cmd` and commit the two pictures in `docs/`. Use a display set to 100 % scaling and at least 1220 × 920 pixels of free desktop, so that the pictures keep their size. `DemoShot.cs` reaches into the window by the names of its fields and methods; if you rename one, it tells you which name it could not find.

## Icon

`app.ico` is the program's icon: the maintainer's mark in green on a transparent background. `build.cmd` puts it into the exe, and the window takes it from there, so it is stored only once. The file is drawn by `tools/MakeIcon.cs`; run `tools\make-icon.cmd` to make it again, for example after adding a size. The mark is based on the maintainer's trademark and is not covered by the MIT license, see [TRADEMARK.md](TRADEMARK.md). Please do not change it in a pull request.

## Making a release

For the maintainer. A release always carries both files.

1. Raise `App.Version` in `src/Lang.cs` and the version in `app.manifest`.
2. Run `build.cmd` and check that both files were built in this run. Then run `tools\make-lang.cmd` and commit the refreshed `lang\TotalDiskTest.pot`.
3. Try the window on a test image file in both languages, and a write test with `--ssd` and with `--flash`.
4. Run `tools\make-screenshots.cmd` if the look of the window changed (the pictures show the version).
5. Update the README in both languages, the page `docs/tested-hardware.md` in both languages, and `CHANGELOG.md`.
6. Scan both files with the antivirus of Windows and note their SHA-256 checksums (`certutil -hashfile <file> SHA256`) for the release notes.
7. Commit, tag `v` plus the version, push, and create the release with both files and the checksums.
8. Download both files from the release page and compare the checksums.

## Checklist for a pull request

- [ ] `build.cmd` finishes without errors or new warnings, for both files
- [ ] All new texts are in both languages and fit in the window in both
- [ ] The change was tried out, and the description says how and on what
- [ ] No write test was run on a disk with data
- [ ] The README is updated if behaviour visible to users changed
