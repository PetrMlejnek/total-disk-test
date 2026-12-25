# Security

Total Disk Test runs with administrator rights, because Windows does not let a program read SMART data or test a disk's surface without them. This page says how to check what you run and how to report a problem.

## Check what you downloaded

- Download the program only from the [Releases](https://github.com/PetrMlejnek/total-disk-test/releases) page of this repository.
- Every release lists the SHA-256 checksum of its files. Compare it with your copy in PowerShell:

  ```powershell
  Get-FileHash .\TotalDiskTest.exe -Algorithm SHA256
  ```

- The files are not digitally signed yet, so Windows may warn about an unknown publisher the first time you run a downloaded copy.
- You can build the program yourself. `build.cmd` needs nothing but Windows: see [Building from source](README.md#building-from-source).

## What the program does

- It never connects to the internet. The links in the bottom line of the window open in your browser.
- It writes to a disk only in a write test, and only after you confirm a dialog that names the disk and says that its data will be erased. Read tests and SMART change nothing on the disk.
- It keeps one small settings file (the language and the tab you used last) in `%APPDATA%\TotalDiskTest`. It installs nothing and changes no Windows settings.

## Supported versions

Fixes go into the newest release only.

## Reporting a vulnerability

Please do not open a public issue for a security problem. Use **Report a vulnerability** on the [Security tab](https://github.com/PetrMlejnek/total-disk-test/security) of this repository, which sends the report privately to the author. Say what you found, how to reproduce it, and which version and file you used. You will get an answer as soon as the author can look at it; this is a one-person project, so please allow a few days.
