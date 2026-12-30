<img src="assets/stowage-1024.png" alt="" width="96" height="96">

# Stowage

Encrypted backups for Windows. Choose a folder or a file, enter a password, and get one encrypted file that you can
store on a USB drive or in a cloud. Stowage reads the finished file back, decrypts it and compares it with the original
data before it tells you that the backup is done.

**[Get Stowage from the Microsoft Store](https://apps.microsoft.com/detail/9MWPPF84QCHC)** for free.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/backup-dark.png">
  <img src="docs/images/backup-light.png" alt="The window of Stowage: what to back up, where to save the backup, and the password">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/progress-dark.png">
  <img src="docs/images/progress-light.png" alt="The second step of a backup, the verification, with its progress">
</picture>

## What it does

- Packs a folder or a file into one `.tar.age` file, encrypted with a password.
- Verifies every backup. The file gets its final name only after the verification succeeds.
- Restores into a new folder and never overwrites existing files.
- Tells you which items could not be backed up, and never presents such a backup as complete.
- Generates strong passwords from seven random words and prints them.
- Works offline. It has no account, no advertising and no analytics. See the [privacy policy](PRIVACY.md).
- Speaks English, Czech, French, German, Italian, Polish, Brazilian Portuguese, Slovak and Spanish.

Stowage needs Windows 10 version 22H2 or Windows 11.

## Restoring without Stowage

Backups use the open [age](https://age-encryption.org) format, so you do not depend on this application. The `age` tool
and the `tar` command, which is a part of Windows, restore them too:

```powershell
age -d -o backup.tar backup.tar.age
tar -xf backup.tar
```

The first command creates the file `backup.tar`, which is not encrypted. Delete it when you are done.

## What to expect from the encryption

Files are encrypted by the age v1 format with a password: the key is derived by scrypt (N = 2<sup>18</sup>) and the
content is encrypted by ChaCha20-Poly1305. This protects a lost USB drive or a leaked cloud account, and it reveals
damaged or modified files.

It does not protect against a weak password, malicious software on your computer, deletion of the backup, or its
replacement with an older one. The size, the name and the time of creation stay visible. A lost password cannot be
recovered. The application has not been audited by an independent party.

Backups contain names, folder structure, content and times of the last change. They do not contain file permissions,
attributes such as Hidden, alternate data streams, or targets of links.

## Building

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet run --project src/Stowage.App
```

```powershell
dotnet test Stowage.slnx
```

Two groups of tests are skipped unless you ask for them:

- Compatibility with the official age tool needs `age` and `age-plugin-batchpass` from its
  [releases](https://github.com/FiloSottile/age/releases) in the folder `tools/age`.
- The test with a file over 4 GB runs when the environment variable `STOWAGE_LARGE_TESTS` is `1`. It needs 13 GB of
  free space.

| Folder | Content |
|---|---|
| `src/Stowage.Core` | The age format, backup, verification and restore, without any user interface |
| `src/Stowage.App` | The WPF application |
| `src/Stowage.Package` | The [MSIX package](src/Stowage.Package/README.md) for the Microsoft Store |
| `tests` | Tests, including the official age test vectors |

## Contact

Report bugs and ideas in the [issues](https://github.com/GrataLuma/Stowage/issues). Never attach your backups or
passwords. Report security problems [privately](SECURITY.md). For anything else, visit
[grataluma.com](https://www.grataluma.com/#contact).

## License

[MIT](LICENSE) © Grata Luma, s.r.o. The licenses of included components are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Stowage is not affiliated with the age project.
