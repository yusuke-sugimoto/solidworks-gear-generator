# SOLIDWORKS Gear Generator

[日本語](README.md) | **English**

A free, open-source involute gear generator for SOLIDWORKS. It builds spur gears, helical gears, internal (ring) gears and complete planetary gear sets as native, fully constrained SOLIDWORKS models.

Tooth profiles are drawn with exact involute and trochoid equations (equation-driven curves), not point approximations.

> **The user interface is in Japanese only.**

![Planetary gear set](docs/planetary.png)

## Features

- External and internal gears, spur, helical (right / left hand) and herringbone (double helical)
- Profile shift, backlash, root fillet and undercut (external gears match the shape a rack cutter would generate)
- Planetary gear sets
  - Change any tooth count or the reduction ratio and the rest is recalculated; each value can be locked
  - Combinations that cannot be assembled are rejected before anything is created
  - Outputs three part files and a positioned assembly, then runs SOLIDWORKS interference detection
- Fully constrained sketches

![Helical planetary gear set with four planets](docs/planetary-helical.png)

## Requirements

- 64-bit Windows with .NET Framework 4.8
- SOLIDWORKS: bring whichever edition you like. It has only been tested on the Windows version of **SOLIDWORKS for Makers** (Design Professional for Makers 2027 SP0, 3DEXPERIENCE R2027x). Browser-based apps such as xDesign are not supported.
- The official [for Makers FAQ](https://www.solidworks.com/solution/solidworks-makers/3dexperience-solidworks-makers) says the product is not compatible with third-party add-ins. The add-in worked in the tested environment, but do not expect vendor support. You can also skip the add-in and run `GearGen.exe` directly.

## Install

1. Download the ZIP from [Releases](https://github.com/yusuke-sugimoto/solidworks-gear-generator/releases/latest) and extract all of it.
2. Close SOLIDWORKS.
3. Run `install.bat` and accept the administrator prompt.
4. Start SOLIDWORKS and open **歯車ジェネレーター** from the Tools menu, or from the **歯車** ribbon tab when a part or assembly is open.

The binaries are not code-signed, so Windows may show a warning. Run `uninstall.bat` to remove the tool.

## Notes

- **Save your open files first.** The tool drives SOLIDWORKS from another process, and SOLIDWORKS did crash during development. After the fix, 40 consecutive builds completed without a crash.
- Do not use SOLIDWORKS while a gear is being created.
- Planetary components are placed as fixed. Float the sun and planets and add mates if you want motion. No carrier is created.
- Backlash `j` is the total for a meshing pair; each gear is thinned by `j/2`.
- Internal gear root fillets are circular arcs, not a generated cutter shape.
- No strength calculation is performed.

## Build

Requires the .NET SDK and an installed copy of SOLIDWORKS, whose API interop DLLs are referenced in place and are not included here.

```powershell
powershell -ExecutionPolicy Bypass -File pack.ps1
# if SOLIDWORKS is installed elsewhere, add:  -SwApi "...\SOLIDWORKS\api\redist"
```

## License

[GNU GPL v3](LICENSE) or later, with an [additional permission](LICENSE-EXCEPTION.md) for combining it with SOLIDWORKS. Commercial use is fine and you do not need to contact the author, but if you distribute this tool, a modified version, or software that includes it, you must provide the source code to the recipients under the same license. Gear models you create with it are yours and are not covered by the GPL. No warranty.

This is an unofficial tool, not affiliated with Dassault Systèmes. SOLIDWORKS is a trademark of Dassault Systèmes. Most of the code was written together with AI (Claude).
