# Contributing to Total Disk Test

Thank you for your interest. Bug reports, test results from your hardware, ideas and pull requests are all welcome. The project is maintained by Petr Mlejnek, who reviews contributions and decides what gets merged.

Issues and pull requests can be written in English or Czech.

## Reporting a problem

Open an issue and include:

- what you did and what happened, and what you expected instead
- the report from **Save report…** for the disk in question (remove the serial number if you prefer)
- how the disk is connected (SATA, NVMe, USB dock or enclosure and which one)
- your Windows version

Reports from hardware listed as "not checked yet" in the [README](README.md#project-status) are especially useful, also when everything works.

## Proposing a change

1. For anything larger than a small fix, open an issue first and describe the idea, so nobody builds something that will not be merged.
2. Fork the repository, make the change on a branch, and open a pull request against `main`.
3. In the pull request say what you changed, why, and how you tested it (which disks, or a test image file).

By submitting a contribution you agree that it is licensed under the project's [MIT license](LICENSE).

## Building

No development tools are needed. `build.cmd` uses the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) and produces `TotalDiskTest.exe`.

That compiler only understands **C# 5**. These newer features do not compile: string interpolation (`$"..."`), `?.`, `nameof`, expression-bodied members, `out var`, auto-property initializers. Please keep it that way, so that anyone can build the tool on a plain Windows installation.

Other ground rules:

- **One exe, no dependencies.** No NuGet packages, no extra DLLs, no installer.
- **x64 only**, .NET Framework 4.x, Windows Forms.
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
| `src/Native.cs` | Windows API declarations, number formatting, colours |
| `src/Lang.cs` | Program name and language handling |
| `app.ico` | The program's icon, see [Icon](#icon) |
| `tools/` | Making the README screenshots and the icon; not part of the program, see [README screenshots](#readme-screenshots) and [Icon](#icon) |

## Texts and languages

- Every text the user sees is written as a pair: `L.T("česky", "English")`. Always provide both.
- SMART attribute names are written as `Český název (English Name)`. In English only the part in parentheses is shown.
- The program name lives in one place: `App.Name` in `src/Lang.cs`. The version (`App.Version`), the author and the project's addresses are next to it. The version is shown in the window title, in the bottom line of the window, in reports and in the file's properties. Raise it in the commit that prepares a release, and tag the release `v` plus that number, for example `v0.1.0`.
- The program must never connect to the internet by itself: no automatic update check, no telemetry. The links in the bottom line only hand an address to the default browser when the user clicks them.
- The address for voluntary contributions is `App.Donate`, next to the version; the repository's Sponsor button takes it from `.github/FUNDING.yml`. It stays a plain link: no pop-ups, no reminders, nothing locked behind a payment, and it is never shown together with a test result. Contributions made through it go to the maintainer.
- Existing code comments are in Czech. New comments may be in English or Czech.
- Adding a third language would need a change to how `L.T` works. Please open an issue to discuss it first.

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
| `--simulate` | Injects artificial errors and slow blocks, to see how they are displayed |
| `--fakeusb2` | Pretends that USB disks run at USB 2.0 speed, to see the warning |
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
| `--autostart read\|write\|both` | Starts a test right after launch |
| `--full` | Uses the full test instead of the quick one with `--autostart` |
| `--erase-serial <S/N>` | Allows an automatically started write test on a real disk, only if its serial number matches. Without it, `--autostart write` refuses to touch a real disk. |
| `--shot <file.png>` | Saves a screenshot of the window after `--shotdelay <ms>` (default 4000) |
| `--doneshot <file.png>` | Saves a screenshot and a report when the test finishes |
| `--exit`, `--exitdone` | Closes the program after the screenshot, or when the test finishes |
| `--switchlang` | Switches the language after the delay, to test switching while running |

## README screenshots

The pictures in the README show made-up example data: a failing hard disk and a worn-out SSD, both named "Demo …" so that nobody takes them for a real product. They are made by `tools/DemoShot.cs`. It opens the real program window on a small temporary file, puts the example data into the window and saves a picture of it. It reads and writes no disk, and it is not part of `TotalDiskTest.exe`.

After a change that alters the look of the window, run `tools\make-screenshots.cmd` and commit the two pictures in `docs/`. Use a display set to 100 % scaling and at least 1220 × 920 pixels of free desktop, so that the pictures keep their size. `DemoShot.cs` reaches into the window by the names of its fields and methods; if you rename one, it tells you which name it could not find.

## Icon

`app.ico` is the program's icon: the maintainer's mark in green on a transparent background. `build.cmd` puts it into the exe, and the window takes it from there, so it is stored only once. The file is drawn by `tools/MakeIcon.cs`; run `tools\make-icon.cmd` to make it again, for example after adding a size. The mark is based on the maintainer's trademark and is not covered by the MIT license, see [TRADEMARK.md](TRADEMARK.md). Please do not change it in a pull request.

## Checklist for a pull request

- [ ] `build.cmd` finishes without errors or new warnings
- [ ] All new texts are in both languages and fit in the window in both
- [ ] The change was tried out, and the description says how and on what
- [ ] No write test was run on a disk with data
- [ ] The README is updated if behaviour visible to users changed
