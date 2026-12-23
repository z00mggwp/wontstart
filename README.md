> **Note:** This project is no longer actively developed. The code and releases stay available.

# wontstart

You double-click a program or a game and nothing happens. Or Windows says that `VCRUNTIME140.dll` was not found, or `0xc000007b`. `wontstart` tells you in plain words what is missing and where to get it.

![wontstart shows that DirectX and Visual C++ 2008 are missing for Game.exe](docs/window.png)

It reads the program the way Windows does, but never starts it. Links go only to the pages of the makers, almost always Microsoft.

**Do not download single DLL files from "DLL fixer" sites.** They rarely help and often bring malware. A missing DLL nearly always belongs to a package you can get from Microsoft, or to the program itself.

With [Scoop](https://scoop.sh):

```
scoop bucket add z00 https://github.com/z00mggwp/scoop-bucket
scoop install z00/wontstart
```

## Use

Download `wontstart.exe` from [Releases](https://github.com/z00mggwp/wontstart/releases), start it, and drop the program or its shortcut on the window. It needs Windows 10 or 11, no installation and no administrator.

For scripts and terminals there is `wontstart-cli.exe`:

```
wontstart-cli Game.exe
wontstart-cli --short *.exe
```

The exit code is 0 when nothing is missing and 1 with a problem. The language is English or Turkish, like your Windows.

## What it finds

| What Windows shows | What is behind it |
|---|---|
| `VCRUNTIME140.dll`, `MSVCP140.dll`, `MSVCR100.dll` was not found | the Visual C++ package, with the right year and the right kind (x86 or x64) |
| `d3dx9_43.dll`, `XINPUT1_3.dll` was not found | the old DirectX files |
| `0xc000007b` | 32-bit and 64-bit files are mixed, or a DLL is damaged |
| The procedure entry point could not be located | a DLL of the wrong version, or a Windows that is too old |
| The side-by-side configuration is incorrect | Visual C++ 2005 or 2008, or a missing assembly |
| This app can't run on your PC | a half download, a program for another processor, a program for DOS |
| nothing at all | .NET is missing, or files were left in the archive |

If nothing is missing, it looks up the last crash that Windows wrote down for this program and explains the error number.

## How it is tested

The [tests](tests/Tests.cs) make small programs that are broken in one way each, for 32 and 64 bit. Windows then really starts them, and its error code has to agree with what `wontstart` said before. In addition I ran it over 1600 programs of a normal Windows to look for false alarms.

## What it cannot see

- Files that a program loads later, while it is running. Plugins and many games do this.
- Mistakes inside the program, copy protection, or an antivirus program that stops it.
- Which .NET a program needs if it was packed into a single file.

## Build

```
powershell -ExecutionPolicy Bypass -File build.ps1 -Tests
build\tests.exe
```

The compiler is part of Windows, nothing has to be installed.

MIT
