# Auralizer

Auralisateur binaural temps réel moderne pour Windows (C# / .NET 10 + C++20).

## Prérequis

* Windows 10 / 11 (x64)
* **Visual Studio 2026** (ou 2022) avec les charges de travail :
  * Développement .NET Desktop (**.NET 10 SDK**)
  * Développement Desktop en C++ (MSVC x64 + Windows 10/11 SDK)
* Git

Les dépendances natives (`miniaudio` et `Valve Steam Audio`) sont téléchargées automatiquement au premier build via [scripts/fetch-native-deps.ps1](scripts/fetch-native-deps.ps1) dans `native/third_party/` (exclu du dépôt Git).

## Structure de la solution (`Auralizer.sln`)

* `src/` — Couches hexagonales C# (.NET 10) :
  * `Auralizer.Domain` — Entités, objets-valeurs et invariants métier.
  * `Auralizer.Application` — Cas d'usage et ports d'application.
  * `Auralizer.Infrastructure` — Adaptateurs (interop native `LibraryImport`, persistance, importateurs).
  * `Auralizer.UI` — Interface desktop Avalonia UI (MVVM).
* `native/` — Moteur audio temps réel et plugins C++20 :
  * `reverb_api/` — Contrat ABI C stable (`auralizer/reverb_plugin_api.h`) + `CMakeLists.txt` pour plugins externes.
  * `Auralizer.Native.Engine` — Cœur natif (`AuralizerEngine.dll`).
  * `Auralizer.Reverb.FdnLight` — Plugin de réverbération chargé dynamiquement (`plugins/reverb/reverb_fdn_light.dll`).
  * `Auralizer.Native.Tests` — Suite de tests C++ (`CppUnitTest`).
* `tests/` — Suite de tests C# (`xUnit`).

## Compilation et tests

Ouvrir `Auralizer.sln` dans Visual Studio (configuration `Debug|x64` ou `Release|x64`), ou en ligne de commande :

```powershell
# Build complet (C++20 + .NET 10)
msbuild Auralizer.sln /restore /p:Configuration=Release /p:Platform=x64 /m

# Tests natifs C++
vstest.console.exe artifacts\native\Release\x64\Auralizer.Native.Tests.dll /Platform:x64

# Tests C# (Domaine + Interop)
dotnet test tests\Auralizer.Tests\Auralizer.Tests.csproj -c Release -p:Platform=x64 --no-build
```

## Documentation projet

* Feuille de route par sprints : [ROADMAP.md](ROADMAP.md)
* Journal des modifications : [CHANGELOG.md](CHANGELOG.md)
