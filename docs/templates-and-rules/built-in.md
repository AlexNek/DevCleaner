# Built-in Templates

Built-in templates are read-only JSON resources shipped with DevCleaner. They are detected automatically for every root and never need to be enabled per root. A folder is reported only when one of its template's **project markers** is present — a folder that merely shares a candidate name without its matching project file is ignored.

## How matching works

- **Candidate directory names** — the folder names a template looks for
- **Marker patterns** — project files that confirm the match; several may be listed, and one match is enough
- **Scope** — either **Direct child of a project folder** (the candidate must sit directly beside the marker file) or **Any descendant inside a project** (the marker may be in any ancestor folder)
- **Suggested decision** — all code/build templates suggest **Recycle Bin**; two dependency templates (virtual environments and legacy NuGet `packages`) suggest **Keep** because recreating them can be costly or impossible
- **Stale non-build folders** — when a matched folder is not a build artifact and is older than the age threshold, the suggestion becomes **Move to Archive**

A confirmed regenerable match is suggested for the Recycle Bin without warnings. Warnings appear only for evidence about that specific folder — see [Investigation](../findings/investigation.md).

## Core languages

| Template | Folders | Confirmed by | Scope |
|----------|---------|--------------|-------|
| **.NET / C#** | `bin`, `obj` | `*.csproj`, `*.vbproj`, `*.fsproj`, `*.vjsproj` | Direct child |
| **JavaScript / TypeScript** | `node_modules` | `package.json` | Direct child |
| **Python** | `__pycache__`, `.pytest_cache`, `.mypy_cache`, `.ruff_cache` | `pyproject.toml`, `setup.py`, `setup.cfg`, `requirements.txt`, `Pipfile` | Any descendant inside a project |
| **Rust / Cargo** | `target` | `Cargo.toml` | Direct child |
| **Java / Maven** | `target` | `pom.xml` | Direct child |
| **Java / Gradle** | `build` | `build.gradle`, `build.gradle.kts`, `settings.gradle`, `settings.gradle.kts` | Direct child |
| **Java / Eclipse** | `bin` | `.project`, `.classpath` | Direct child |
| **Java / IntelliJ IDEA** | `out` | `*.iml` | Direct child |
| **C / C++** | `build`, `out`, `cmake-build-debug`, `cmake-build-release`, `cmake-build-relwithdebinfo`, `cmake-build-minsizerel` | `CMakeLists.txt`, `Makefile`, `meson.build` | Any descendant inside a project |

!!! note "Custom build directories"
    A C/C++ project with a custom build directory name needs an explicit [custom rule](custom-rules.md).

## Web front-end and frameworks

| Template | Folders | Confirmed by |
|----------|---------|--------------|
| **Next.js** | `.next` | `next.config.js`, `next.config.mjs`, `next.config.ts`, `next.config.cjs` |
| **Nuxt** | `.nuxt`, `.output` | `nuxt.config.js`, `nuxt.config.ts`, `nuxt.config.mjs` |
| **SvelteKit** | `.svelte-kit` | `svelte.config.js`, `svelte.config.ts` |
| **Angular** | `.angular` | `angular.json` |
| **Vite** | `dist` | `vite.config.js`, `vite.config.ts`, `vite.config.mjs`, `vite.config.cjs`, `vite.config.mts`, `vite.config.cts` |
| **Vue CLI** | `dist` | `vue.config.js`, `vue.config.ts`, `vue.config.mjs`, `vue.config.cjs` |
| **Astro** | `.astro` | `astro.config.mjs`, `astro.config.js`, `astro.config.ts` |
| **Docusaurus** | `.docusaurus`, `build` | `docusaurus.config.js`, `docusaurus.config.ts`, `docusaurus.config.mjs` |
| **Gatsby** | `.cache`, `public` | `gatsby-config.js`, `gatsby-config.ts`, `gatsby-config.mjs` |
| **Turborepo** | `.turbo` | `turbo.json` |
| **Parcel** | `.parcel-cache` | `.parcelrc` |
| **Expo** | `.expo` | `app.config.js`, `app.config.ts`, `app.json` |

## Documentation sites

| Template | Folders | Confirmed by |
|----------|---------|--------------|
| **Jekyll** | `_site`, `.jekyll-cache` | `_config.yml`, `_config.yaml` |
| **MkDocs** | `site` | `mkdocs.yml`, `mkdocs.yaml` |
| **Sphinx** | `_build` | `conf.py` |

## Mobile and other languages

| Template | Folders | Confirmed by | Scope |
|----------|---------|--------------|-------|
| **Dart / Flutter** | `.dart_tool`, `build` | `pubspec.yaml`, `pubspec.yml` | Direct child |
| **Swift Package Manager** | `.build` | `Package.swift` | Direct child |
| **Scala / sbt** | `target` | `build.sbt` | Any descendant inside a project |
| **Clojure** | `target` | `deps.edn`, `project.clj` | Direct child |
| **Haskell / Stack** | `.stack-work` | `stack.yaml`, `stack.yaml.lock` | Direct child |
| **Haskell / Cabal** | `dist-newstyle` | `*.cabal`, `cabal.project` | Direct child |
| **OCaml / Dune** | `_build` | `dune-project`, `dune` | Direct child |
| **Elixir / Mix** | `_build` | `mix.exs` | Direct child |
| **Erlang / rebar3** | `_build` | `rebar.config` | Direct child |
| **Zig** | `zig-out`, `.zig-cache`, `zig-cache` | `build.zig` | Direct child |
| **Unreal Engine** | `Intermediate`, `DerivedDataCache`, `Binaries` | `*.uproject` | Direct child |
| **Godot** | `.godot` | `project.godot` | Direct child |

## Infrastructure and developer tools

| Template | Folders | Confirmed by |
|----------|---------|--------------|
| **Terraform** | `.terraform` | `*.tf`, `*.tf.json` |
| **AWS CDK** | `cdk.out` | `cdk.json` |
| **Serverless Framework** | `.serverless` | `serverless.yml`, `serverless.yaml`, `serverless.json`, `serverless.ts`, `serverless.js` |
| **Firebase CLI** | `.firebase` | `firebase.json` |
| **Netlify CLI** | `.netlify` | `netlify.toml` |
| **Cloudflare Wrangler** | `.wrangler` | `wrangler.toml`, `wrangler.json`, `wrangler.jsonc` |

## Dependencies, caches and special cases

| Template | Folders | Confirmed by | Notes |
|----------|---------|--------------|-------|
| **Python virtual environment** | `.venv`, `venv` | Python project markers | Suggested decision **Keep** — large, and recreating requires reinstalling packages |
| **NuGet packages** | `packages` | `*.csproj`, `*.sln`, `*.slnx` | Suggested decision **Keep** — the legacy `packages` folder holds exact restored versions; old, unlisted or privately hosted packages may not be downloadable again |
| **Generic output folders** | `dist`, `out`, `build`, `artifacts` | `*.csproj`, `package.json`, `Cargo.toml`, `pyproject.toml`, `setup.py`, `pom.xml`, `build.gradle`, `build.gradle.kts`, `CMakeLists.txt` | Requires **build-output evidence** — see below |
| **Test results** | `TestResults` | `*.csproj`, `*.sln`, `*.slnx` | Suggested **Recycle Bin**; past results are lost and the folder may contain large `.dmp` crash dumps |
| **Gradle project cache** | `.gradle` | Gradle build metadata | Suggested **Recycle Bin**; Gradle recreates it on the next build |
| **PHP / Composer** | `vendor` | `composer.json` | Dependency folder — reinstalling requires `composer install` and network access |
| **Go module vendor** | `vendor` | `go.mod` | Dependency folder — restoring requires `go mod vendor` or `go mod download` and network access |

!!! note "Templates that are never reported"
    The Visual Studio `.vs` folder holds local IDE options that are not regenerated, so it is **never** reported as a cleanup finding.

## Build-output evidence for generic folders

Generic names (`dist`, `out`, `build`, `artifacts`) are not trusted on their own. The contents must show generated build output:

- **Hashed bundle files** — generated bundle names carrying a content hash in any letter case (for example Angular's `chunk-3VXGUNJR.js`)
- **Named bundle suffixes** — such as esbuild's `game.bundle.js` or `app.bundle.css`
- **Declared output directories** — plain-named generated files when a project build configuration beside the folder declares it as its output directory, for example a Rollup `rollup.config.js` with `output.dir`, Vite/esbuild `outDir`/`--outdir`, Angular `outputPath`, tsconfig `outDir` or a webpack output path

What this means in practice:

- Folders holding only hand-authored files are **not reported**
- Folders of vendored third-party packages copied into another project (for example web assets under `wwwroot`, such as `wwwroot/plugins/ionicons/dist`) are **not reported**
- A folder mixing generated output with hand-authored files is kept with a **Mixed content** warning naming one example of each
- A folder with files but no build-output evidence (archives, documents) is kept with a **No build output recognized** warning naming an example file

## Hiding templates

Individual built-in templates can be hidden in **Settings… → Visible templates**. All built-in templates are visible by default, and hidden templates are skipped during scans. Built-in templates are read-only — duplicate one in **Settings… → Templates** to create an editable user copy.

See [Settings → Templates](../settings.md#templates) for an annotated screenshot of the template list and its fields.
