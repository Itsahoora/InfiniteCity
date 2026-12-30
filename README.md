 <div align="center">

# 🌌 INFINITE CITY

### `INFINITE CITY // PROCEDURAL URBAN SIMULATION`

**A city without boundaries. A world built by algorithms.**

A procedural 3D urban environment powered by Godot Engine and C# — featuring dynamic districts, streamed world chunks, autonomous traffic, atmospheric systems, and a living day-and-night cycle.

<br/>

[![Godot](https://img.shields.io/badge/GODOT-4.8%20.NET-478CBF?style=for-the-badge&logo=godot-engine&logoColor=white)](https://godotengine.org/)
[![CSharp](https://img.shields.io/badge/C%23-12-68217A?style=for-the-badge&logo=csharp&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/PLATFORM-WINDOWS%20x64-0078D4?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/Itsahoora/InfiniteCity/releases)

<br/>

[ 🚀 DOWNLOAD ](https://github.com/Itsahoora/InfiniteCity/releases)　[ 📡 SOURCE CODE ](https://github.com/Itsahoora/InfiniteCity)　[ 🐛 REPORT ISSUE ](https://github.com/Itsahoora/InfiniteCity/issues)

<br/>

<img src="https://capsule-render.vercel.app/api?type=rect&color=0:050816,50:101B38,100:182B50&height=3" width="100%" />

**WORLD STATUS:** `PROCEDURAL`　 **ENGINE:** `ONLINE`　 **GENERATION:** `ACTIVE`

</div>

---

<div align="center">

## ◈ SYSTEM OVERVIEW

*An urban environment generated through interconnected simulation systems.*

</div>

InfiniteCity is a procedural 3D city exploration project built using **Godot Engine 4.8 .NET**, **C# 12**, and **.NET 10**.

Instead of relying entirely on manually constructed levels, InfiniteCity uses procedural systems to organize and populate its environment. Its architecture is built around a chunk-based world, allowing the city to be managed in smaller sections as exploration progresses.

The project combines procedural generation with real-time environmental simulation to create an evolving urban environment.

<details>
<summary>📊 <b>PROJECT SPECIFICATIONS</b></summary>

| SYSTEM | SPECIFICATION |
|:---|:---|
| Project designation | InfiniteCity |
| Engine | Godot 4.8 .NET |
| Primary language | C# 12 |
| Runtime target | .NET 10 |
| Environment | Procedural 3D city |
| World architecture | Chunk-based |
| Chunk dimensions | 128 × 128 world units |
| District system | 6 districts |
| Export target | Windows Desktop x64 |
| Automated verification | 20 self-test checks |
| Build infrastructure | GitHub Actions |

</details>

---

<div align="center">

# 🛰️ 01 — WORLD SYSTEMS

`WORLD GENERATION // ENVIRONMENT // SIMULATION`

</div>

## 🏙️ Procedural Urban Generation

The city is constructed through interconnected procedural generation systems.

Rather than treating the environment as a collection of unrelated objects, the generation architecture organizes urban elements into a coherent world.

| MODULE | DESCRIPTION |
|:---|:---|
| 🗺️ Urban Layout | Organizes the overall city structure |
| 🛣️ Road Network | Defines road layouts and connectivity |
| 🏢 Building System | Populates urban areas with buildings |
| 🌉 Infrastructure | Supports bridges and environmental structures |
| 🌳 Environment | Adds props and environmental details |
| 🧭 District System | Organizes the city into six distinct districts |

## 🧭 Six-District Architecture

The city is organized into six distinct districts.

Each district contributes to the overall urban layout and provides a foundation for environmental variation.

```text
       ┌─────────────────────────────┐
       │       INFINITE CITY         │
       │      URBAN WORLD CORE       │
       └──────────────┬──────────────┘
                      │
           ┌──────────┴──────────┐
           │   DISTRICT SYSTEM   │
           └──────────┬──────────┘
                      │
        ┌─────┬─────┬─────┬─────┐
        │ D01 │ D02 │ D03 │ D04 │
        └─────┴─────┴─────┴─────┘
                 ┌─────┬─────┐
                 │ D05 │ D06 │
                 └─────┴─────┘
```

*District identifiers are illustrative; they do not imply particular district names or a fixed geographic arrangement.*

## 🚦 Dynamic Traffic

Traffic adds movement and activity to the generated environment.

The city includes a vehicle traffic system that contributes to the feeling of an active urban space.

## 🌗 Dynamic Time System

The world supports a changing day-and-night cycle.

Lighting and environmental presentation change over time, giving the same city different visual conditions throughout the cycle.

## 🌧️ Weather & Atmosphere

Weather systems introduce environmental variation.

Together with the time system, they make the environment more dynamic and provide a foundation for richer atmospheric presentation.

---

<div align="center">

# ⚙️ 02 — SIMULATION CORE

`WORLD MANAGEMENT // CHUNK PIPELINE`

</div>

## 🧩 Chunk-Based World Architecture

InfiniteCity divides its world into chunks measuring:

<pre align="center">
  ┌─────────────────────────────┐
  │                             │
  │        128 × 128            │
  │        WORLD UNITS          │
  │                             │
  └─────────────────────────────┘
       CHUNK DIMENSIONS
</pre>

Chunk-based organization makes large environments easier to manage.

Instead of treating the entire city as one permanently active scene, the architecture allows world sections to be handled independently.

### Why chunks?

- 📦 More manageable world organization.
- 🧠 Better control over active world sections.
- 🌍 A foundation for large-scale environments.
- 🔄 More flexible generation and unloading.
- ⚡ Opportunities for performance optimization.

### Engineering considerations

| AREA | ENGINEERING CONCERN |
|:---|:---|
| Generation | Consistent procedural output |
| Boundaries | Correct connections between neighboring chunks |
| Ownership | Clear responsibility for generated objects |
| Lifecycle | Safe creation and unloading |
| Performance | Avoiding expensive frame-time spikes |
| Coordinates | Handling large world positions consistently |

## 🧬 Conceptual System Architecture

```mermaid
flowchart TD
    A["🌌 INFINITE CITY"] --> B["WORLD ENGINE"]
    A --> C["SIMULATION CORE"]
    A --> D["PRESENTATION LAYER"]

    B --> E["District Management"]
    B --> F["Chunk Management"]
    B --> G["Procedural Generation"]

    G --> H["Road Networks"]
    G --> I["Buildings"]
    G --> J["Environment"]

    C --> K["Traffic"]
    C --> L["Time System"]
    C --> M["Weather"]

    D --> N["3D Rendering"]
    D --> O["Graphics Settings"]
```

*Conceptual architecture diagram, not a literal representation of every source-code dependency.*

---

<div align="center">

# 🎮 03 — EXPLORATION INTERFACE

`PLAYER INPUT // NAVIGATION`

</div>

| INPUT | ACTION |
|:---|:---|
| `W` | Move forward |
| `S` | Move backward |
| `A` | Move left |
| `D` | Move right |
| `MOUSE` | Look around |
| `SPACE` | Jump |
| `SHIFT` | Sprint |
| `ESC` | Release mouse / pause interaction |

<details>
<summary>🎛️ <b>GRAPHICS & PERFORMANCE</b></summary>

InfiniteCity includes configurable graphics settings and rendering-related options.

Performance depends on several factors:

- Active world chunk count.
- Visible geometry.
- Material and rendering complexity.
- Lighting and shadow calculations.
- Traffic simulation.
- Weather and atmospheric effects.
- Resource lifecycle management.

**Optimization suggestions**

1. Reduce graphics quality if performance is limited.
2. Close unnecessary background applications.
3. Keep graphics drivers updated.
4. Test exported builds separately from editor performance.
5. Compare performance under different graphics configurations.

</details>

---

<div align="center">

# 🖥️ 04 — DEPLOYMENT

`WINDOWS DESKTOP // x64`

</div>

## 🚀 Get InfiniteCity

The easiest way to experience InfiniteCity is through a prebuilt release.

<div align="center">

### 📥 DOWNLOAD CENTER

**Latest available build**

[![Download](https://img.shields.io/badge/GET%20INFINITECITY-DOWNLOAD%20RELEASE-5865F2?style=for-the-badge&logo=github&logoColor=white)](https://github.com/Itsahoora/InfiniteCity/releases/latest)

</div>

### Installation

1. Open the [Releases page](https://github.com/Itsahoora/InfiniteCity/releases).
2. Select the latest available release.
3. Download the Windows x64 artifact.
4. Extract the archive if necessary.
5. Launch the application.

## 💻 System Requirements

| COMPONENT | REQUIREMENT |
|:---|:---|
| OS | Windows |
| Architecture | x64 |
| Graphics | Godot-compatible 3D graphics hardware |
| Storage | Sufficient space for application resources |
| Runtime | Depends on export configuration |

> Exact minimum and recommended hardware specifications have not yet been established.

---

<div align="center">

# 🧪 05 — DEVELOPMENT ENVIRONMENT

`SOURCE ACCESS // BUILD PIPELINE`

</div>

## 🛠️ Technology Stack

| TECHNOLOGY | ROLE |
|:---|:---|
| 🔵 Godot 4.8 .NET | Game engine |
| 🟣 C# 12 | Core application logic |
| 🟣 .NET 10 | Runtime and build tooling |
| ⚙️ Godot Scene System | Scene composition |
| 🎨 Godot Rendering | Visual presentation |
| 🛰️ GitHub Actions | CI/CD automation |

## 📡 Build From Source

### Prerequisites

Install the following:

- [Git](https://git-scm.com/)
- [Godot Engine 4.8 .NET](https://godotengine.org/download/)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

**Important:** Use the .NET-enabled Godot editor. The standard Godot editor does not provide the required C# tooling.

### 01 — Clone the repository

```bash
git clone https://github.com/Itsahoora/InfiniteCity.git
cd InfiniteCity
```

### 02 — Restore dependencies

```bash
dotnet restore
```

### 03 — Compile the project

```bash
dotnet build
```

### 04 — Open the project

Open `project.godot` using Godot 4.8 .NET.

Run the main scene from the editor.

### 05 — Export

The repository includes a Windows Desktop export preset.

1. Open **Project → Export**.
2. Select **Windows Desktop**.
3. Configure the export destination.
4. Export the project.

---

<div align="center">

# 🔬 06 — QUALITY ASSURANCE

`AUTOMATED TESTING // CONTINUOUS INTEGRATION`

</div>

InfiniteCity uses GitHub Actions to automate verification and release builds.

<details>
<summary>📋 <b>PIPELINE SPECIFICATION</b></summary>

Workflow:

`.github/workflows/build-release.yml`

| EVENT | BEHAVIOR |
|:---|:---|
| Push | Runs the automated pipeline |
| Manual dispatch | Allows a manually triggered run |
| Version tag (`v*`) | Uses the pushed version tag |
| Regular push | Generates a build identifier |

The workflow includes:

- 🏗️ Windows desktop export.
- 🧪 Automated self-tests.
- 📦 Build artifact generation.
- 🚀 Release publishing.

</details>

## 🧪 Self-Test System

The project includes a self-test suite containing:

<pre align="center">
       ┌────────────────────────────┐
       │       SELF-TEST CORE       │
       ├────────────────────────────┤
       │                            │
       │       20 CHECKS            │
       │                            │
       │   + INFORMATIONAL          │
       │       BENCHMARK            │
       │                            │
       └────────────────────────────┘
</pre>

The self-test system helps validate important project behavior and identify regressions.

## 📊 Build Monitoring

[![GitHub Actions](https://img.shields.io/badge/GITHUB%20ACTIONS-MONITOR%20BUILDS-2088FF?style=for-the-badge&logo=github-actions&logoColor=white)](https://github.com/Itsahoora/InfiniteCity/actions)

---

<div align="center">

# 🗂️ 07 — REPOSITORY STRUCTURE

`SOURCE CODE // PROJECT ORGANIZATION`

</div>

The following is a simplified conceptual overview. Refer to the actual repository for the complete directory structure.

```text
InfiniteCity/
│
├── .github/
│   └── workflows/
│       └── build-release.yml
│
├── Assets/
│   └── ...
│
├── Scenes/
│   └── ...
│
├── Scripts/
│   └── ...
│
├── src/
│   └── Tests/
│       └── SelfTest.cs
│
├── project.godot
├── InfiniteCity.csproj
├── export_presets.cfg
└── README.md
```

### Architecture principles

- 🧩 Modular systems.
- 🔗 Explicit dependencies.
- 🌍 Scalable world management.
- ⚙️ Separation of simulation and presentation.
- 🧪 Testable application logic.
- 📦 Clear resource ownership.

---

<div align="center">

# 🛠️ 08 — TROUBLESHOOTING

`DIAGNOSTICS // SYSTEM RECOVERY`

</div>

<details>
<summary>⚠️ Godot does not recognize the C# project</summary>

Make sure you installed Godot 4.8 .NET rather than the standard editor.

</details>

<details>
<summary>⚠️ .NET compilation fails</summary>

Check the installed SDK:

```bash
dotnet --info
dotnet restore
dotnet build
```

Make sure you are running the commands from the repository root.

</details>

<details>
<summary>⚠️ Exported application does not launch</summary>

Review the export preset and verify that the required project resources were included.

Check whether the exported application requires an external .NET runtime.

</details>

<details>
<summary>⚠️ Performance is lower than expected</summary>

Try lowering graphics settings, checking active world complexity, and comparing editor performance with an exported build.

</details>

<details>
<summary>⚠️ GitHub Actions build fails</summary>

Open the failed workflow run and inspect the first failing step.

[Open GitHub Actions](https://github.com/Itsahoora/InfiniteCity/actions)

</details>

---

<div align="center">

# 🧭 09 — FUTURE DEVELOPMENT

`ROADMAP // EXPANSION`

</div>

InfiniteCity is an evolving project. Its procedural architecture provides a foundation for future improvements.

Potential development directions:

| AREA | POSSIBLE EXPANSION |
|:---|:---|
| 🏙️ World generation | More varied buildings and districts |
| 🚘 Traffic | More sophisticated traffic behavior |
| 🌦️ Environment | Expanded weather and atmospheric effects |
| 🌍 Streaming | Improved chunk management |
| 🛣️ Infrastructure | More detailed urban systems |
| 🎨 Rendering | Visual and performance improvements |
| 🔬 Diagnostics | Expanded tests and development tools |
| 💾 Persistence | Further world-state management capabilities |

*These are possible development directions, not claims that the features are already implemented or scheduled.*

---

<div align="center">

# 🤝 10 — CONTRIBUTING

`COMMUNITY // COLLABORATION`

</div>

Contributions, bug reports, and ideas are welcome.

### 🐛 Report an issue

[Open an issue](https://github.com/Itsahoora/InfiniteCity/issues)

Include:

- A clear description.
- Steps to reproduce.
- Your operating system.
- Project version or commit.
- Relevant logs or screenshots.

### 💡 Suggest an improvement

[Start a discussion](https://github.com/Itsahoora/InfiniteCity/discussions)

Explain the problem, the intended improvement, and how it could fit into the existing project.

### 🔧 Submit a contribution

Before opening a pull request:

1. Keep changes focused.
2. Build the project successfully.
3. Run the available self-tests.
4. Check for regressions.
5. Describe your changes clearly.

---

<div align="center">

# 📜 LICENSE

See the [`LICENSE`](LICENSE) file for the applicable license and usage terms.

<br/>

<img src="https://capsule-render.vercel.app/api?type=rect&color=0:182B50,50:101B38,100:050816&height=3" width="100%" />

## 🌌 INFINITE CITY

### `THE CITY IS NOT BUILT. IT IS GENERATED.`

**Procedural worlds. Dynamic systems. Infinite possibilities.**

<br/>

[![Repository](https://img.shields.io/badge/EXPLORE%20THE%20SOURCE-GITHUB-FFFFFF?style=for-the-badge&logo=github&logoColor=black)](https://github.com/Itsahoora/InfiniteCity)

<sub>ENGINEERED WITH GODOT 4.8 .NET · POWERED BY C#</sub>

</div>
