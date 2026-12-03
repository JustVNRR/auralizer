---
_layout: landing
---

<div align="center">

<img src="images/auralizer-logo.png" alt="Logo Auralizer" width="96" />

# Documentation Auralizer

**Auralisateur binaural 3D temps réel pour Windows (.NET 10 + C++20)**

</div>

Auralizer combine une architecture applicative hexagonale en **C# / .NET 10** (Avalonia MVVM + Silk.NET OpenGL) avec un moteur DSP **C++20 lock-free** s'appuyant sur **miniaudio (WASAPI)**, **Valve Steam Audio (`libphonon`)** et **Intel Embree**.

---

## Explorer la documentation

| Section | Contenu | Accès |
| :--- | :--- | :--- |
| **Guide utilisateur** | Prise en main, modes de caméra, plein écran immersif, raccourcis clavier/souris, mixage et export WAV | [Ouvrir le guide utilisateur](USER_GUIDE.md) |
| **Architecture logicielle** | Architecture hexagonale, pipeline DSP C++20 lock-free, ABI C des plugins, rendu OpenGL/MVVM et persistance | [Explorer l'architecture](architecture/overview.md) |
| **SDK Plugins de réverbération** | Contrat C `AuralizerReverbPluginV1`, exemple CMake et règles temps réel pour plugins externes (CUDA/OptiX) | [Lire le guide SDK](REVERB_PLUGIN_SDK.md) |
| **Référence API .NET** | Documentation complète des namespaces `Domain`, `Application`, `Infrastructure` et `UI` générée par Roslyn | [Consulter l'API](api/Auralizer.Domain.Entities.yml) |

> [!TIP]
> Les documents d'architecture utilisent des diagrammes **Mermaid** et des liens croisés `xref:` directement reliés aux types C# du projet.
