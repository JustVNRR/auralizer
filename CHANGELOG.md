# Changelog

Toutes les modifications notables apportées à ce projet seront documentées dans ce fichier.

Le format repose sur [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/), et ce projet adhère au [Semantic Versioning](https://semver.org/lang/fr/).

## [Unreleased]

## [0.1.0] - 2026-12-01 — Sprint 0 : Socle Visual Studio, ABI native, tests et CI/CodeQL

### Ajouté
- Solution Visual Studio unifiée [Auralizer.sln](Auralizer.sln) (`Debug|x64` et `Release|x64`) combinant `.NET 10` (C#) et `C++20` (MSVC).
- Squelette hexagonal C# : `Auralizer.Domain` (`Vector3D`), `Auralizer.Application` (`IAudioEnginePort`), `Auralizer.Infrastructure` (`NativeEngineBridge` via `[LibraryImport]`), `Auralizer.UI` (fenêtre Avalonia).
- Squelette natif C++20 :
  - Contrat ABI C stable dans `native/reverb_api/include/auralizer/reverb_plugin_api.h` (+ `CMakeLists.txt` pour SDK plugins externes).
  - `Auralizer.Native.Engine` (`AuralizerEngine.dll`) et plugin dynamique initial `Auralizer.Reverb.FdnLight` (`plugins/reverb/reverb_fdn_light.dll`).
- Feuille de route complète ([ROADMAP.md](ROADMAP.md)) et documentation initiale ([README.md](README.md)).

### Infrastructure / CI
- Configuration du dépôt : `.gitignore` (exclusion de `auralisateur-legacy/`, archives et artefacts de build), `.editorconfig`, `.clang-format`, `Directory.Build.props`, `Directory.Packages.props`.
- Workflows GitHub Actions : build + tests C#/C++ (`ci.yml`) et analyse statique CodeQL C# + C++ (`codeql.yml`).

### Tests
- Suite C++ (`Auralizer.Native.Tests`) vérifiant les versions ABI du moteur et le chargement dynamique (`LoadLibraryW`) de `reverb_fdn_light.dll`.
- Suite C# xUnit (`Auralizer.Tests`) vérifiant `Vector3D` et l'interop P/Invoke avec `AuralizerEngine.dll`.
