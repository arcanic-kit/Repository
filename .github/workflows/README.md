# GitHub Actions CI/CD Setup

This directory contains GitHub Actions workflows for the Arcanic.Repository project.

## Workflows

### 1. Build and Test Workflow (`build-and-test.yml`)

**Triggers:**
- Pushes to the `main` branch
- Pull requests to the `main` branch

**What it does:**
- Builds the solution and runs the tests against .NET 10 and 11 (the abstractions, the core package with a fake session, the EF Core and Dapper packages on SQLite in memory, alone and mixed, the OpenTelemetry add-on against the OpenTelemetry SDK, and the source generator through the compiler API). The build enforces the code style of `.editorconfig` and, in the libraries, the trimming and AOT analyzers
- Runs all tests with code coverage collection (coverlet.MTP, Cobertura output), uploaded as the `test-results` artifact
- Validates package creation
- Uses the `Arcanic.Repository.slnx` solution file

### 2. Release Workflow (`release.yml`)

**Triggers:**
- Push of version tags (e.g., `v11.0.0`, `v11.0.0-beta.1`)
- Manual workflow dispatch with version input

**What it does:**
- Validates the version is SemVer (prereleases such as `11.0.0-beta.1` are supported) and that the commit is on `main`
- Builds the solution and runs the tests against .NET 10 and 11
- Packs the `src/` projects (only those are packable), which also runs package validation (the API is the same across target frameworks)
- Uploads packages as GitHub artifacts with 90-day retention
- Publishes to GitHub Packages
- Creates a GitHub release with the packages attached, using `.github/release-notes/v<version>.md` as notes when it exists (generated notes otherwise)
- Publishes to NuGet.org last, with NuGet Trusted Publishing

## Setup Requirements

### NuGet.org (Trusted Publishing)

No long-lived API key is stored. The workflow exchanges a GitHub OIDC token for a short-lived NuGet API key (`NuGet/login@v1`).

1. On nuget.org, add a trusted publishing policy for the `arcanic-kit/Repository` repository, workflow file `release.yml`, environment `release`
2. In the repository settings, create the `release` environment (with any protection rules you want)
3. Add the `NUGET_USER` secret: the nuget.org profile name that owns the packages

### GitHub Packages

Uses the built-in `GITHUB_TOKEN`; the workflow requests `packages: write`.

## Releasing

1. Set `VersionPrefix` in `src/Directory.Build.props` to the version you're releasing
2. Add `.github/release-notes/v<version>.md` (list breaking changes with migration guidance)
3. Merge to `main`, then tag the commit and push the tag:

```bash
git tag v11.0.0
git push origin v11.0.0
```

## Packages

- `Arcanic.Repository.Abstractions`
- `Arcanic.Repository`
- `Arcanic.Repository.EntityFrameworkCore`
- `Arcanic.Repository.Dapper`
- `Arcanic.Repository.Dapper.Sqlite`
- `Arcanic.Repository.OpenTelemetry`
