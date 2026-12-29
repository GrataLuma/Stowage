# Package for the Microsoft Store

```powershell
dotnet build src/Stowage.Package
```

This creates `src/Stowage.Package/bin/Stowage_1.0.0.0_x64.msix`. The package includes .NET, because the Store cannot
install it. It is not signed, because the Store signs it after the certification.

- The version is in `src/Directory.Build.props`. Increase it for each submission. The fourth number belongs to the Store.
- The files in `Images` are rendered from the SVG files by `assets/build-icons.py`.

## Installing for a test

Turn on the developer mode in Windows Settings. The package does not have to be signed then.

```powershell
Add-AppxPackage -Register src\Stowage.Package\obj\layout\AppxManifest.xml
```

Remove it before you install Stowage from the Store:

```powershell
Get-AppxPackage GrataLuma.Stowage | Remove-AppxPackage
```

Things that behave differently only in an installed application: the icon in the Start menu and in the taskbar, the place
where the settings are stored, and backups to `AppData`, which are refused because Windows would redirect them.

## Windows App Certification Kit

Install it from the Windows SDK and run it in a terminal opened as an administrator, in the root of the repository:

```powershell
& "C:\Program Files (x86)\Windows Kits\10\App Certification Kit\appcert.exe" reset
```

```powershell
& "C:\Program Files (x86)\Windows Kits\10\App Certification Kit\appcert.exe" test -appxpackagepath "$PWD\src\Stowage.Package\bin\Stowage_1.0.0.0_x64.msix" -reportoutputpath "$PWD\src\Stowage.Package\bin\wack.xml"
```

The optional test “Blocked executables” reports findings that do not affect the result. They are accidental matches of
short names inside .NET and BouncyCastle, and the fact that Stowage opens File Explorer.
