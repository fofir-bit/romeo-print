# Releasing a new version
1. Bump `<Version>` in src/RomeoPrint.csproj.
2. `dotnet publish src -c Release -o out` (on Linux: needs the WindowsDesktop SDK folder from Microsoft's dotnet-sdk .deb).
3. Copy out/RomeoPrint.exe to update/RomeoPrint-<ver>.exe.
4. `python3 tools/sign_release.py update/RomeoPrint-<ver>.exe <ver> https://raw.githubusercontent.com/fofir-bit/romeo-print/main/update/RomeoPrint-<ver>.exe <private-key.pem> "<notes in Hebrew>" > update/latest.json`
5. Commit and push to main. Remove exe files older than the previous version to keep the repo small.
The private key is NOT in this repo. Never replace the key: installed copies only trust the public key built into them.
