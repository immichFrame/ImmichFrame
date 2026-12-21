# Immich v4 Backend Compatibility Implementation Plan

> **For Hermes:** Implement this plan directly; do not use subagents or modify Android clients/devices.

**Goal:** Make the ImmichFrame backend accept Immich v4 search responses so existing static Android frames work without an APK or device change.

**Architecture:** Keep the working v3.3.5 client schema and apply a minimal compatibility overlay: make only the fields removed by Immich v4 optional (`albums`, `facets`, and `total`). Regenerate the NSwag client, add regression coverage, and deploy only the ImmichFrame backend service after live verification. A full v4 schema replacement was rejected because it triggered an unrelated NSwag/converter failure.

**Tech Stack:** .NET 10, NSwag 14.6.3, NUnit, Docker, Immich v4.0.0.

---

### Task 1: Prove the regression

**Objective:** Reproduce the v4 deserialization failure with the current generated client.

**Files:**
- Create: `ImmichFrame.Core.Tests/Api/ImmichApiV4CompatibilityTests.cs`

**Status:** Complete. The test feeds a v4-shaped `SearchResponseDto` without `albums` or `facets` through `SearchAssetsAsync` and initially failed with `Required property 'facets' not found`.

**Verification command:**
```bash
docker run --rm --user "$(id -u):$(id -g)" -e HOME=/tmp \
  -e NUGET_PACKAGES=/home/thomas/.nuget/packages \
  -v /home/thomas/projects/ImmichFrame:/src \
  -v /home/thomas/.nuget/packages:/home/thomas/.nuget/packages \
  -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet test ImmichFrame.Core.Tests/ImmichFrame.Core.Tests.csproj \
  --filter 'FullyQualifiedName~ImmichApiV4CompatibilityTests' --nologo
```

### Task 2: Apply the compatibility overlay

**Objective:** Accept v4 responses without replacing the entire client schema.

**Files:**
- Modify: `ImmichFrame.Core/OpenAPIs/immich-openapi-specs.json`

**Steps:**
1. Remove `albums` from `SearchResponseDto.required`.
2. Remove `facets` and `total` from `SearchAssetResponseDto.required`.
3. Leave the properties themselves in place so older responses remain compatible; v4 responses may omit them.
4. Regenerate the client and require the Task 1 regression test to pass.

### Task 3: Cover date serialization and backend configuration

**Objective:** Preserve valid v4 requests and migrate the existing backend environment settings without changing frames.

**Files:**
- Create: `ImmichFrame.Core.Tests/Helpers/SearchFiltersTests.cs`
- Backend-only deployment: `personal-vm:/home/thomas/docker/immichframe/config/Settings.json`

**Steps:**
1. Verify `takenAt.gt` serializes with an explicit timezone; use `DateParseHandling.None` when inspecting the JSON so the test reads the original string.
2. Migrate the existing backend environment values into `Settings.json` with `General` and one `Accounts` entry, preserving credentials without printing them.
3. Restart only the backend so database mode imports the file once. Do not modify Android source, APKs, or frame configuration.

### Task 4: Verify the complete backend

**Objective:** Prove the fix works without regressions.

**Status:** Complete.
- Targeted v4 regression test: PASS.
- Full solution: **84 core tests and 38 WebApi tests passed**.
- Backend image built as `immichframe:v4-compat-20261221` and loaded on `personal-vm` with the same image ID.
- Live backend verification: `/api/Asset` returned 25 items and `/api/Asset/RandomImageAndInfo` returned HTTP 200 with image data; no old deserialization errors remained.

**Verification command:**
```bash
docker run --rm --user "$(id -u):$(id -g)" -e HOME=/tmp \
  -e NUGET_PACKAGES=/home/thomas/.nuget/packages \
  -v /home/thomas/projects/ImmichFrame:/src \
  -v /home/thomas/.nuget/packages:/home/thomas/.nuget/packages \
  -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet test ImmichFrame.sln --no-restore --nologo --verbosity minimal
```

### Task 5: Publish the implementation

**Objective:** Preserve the fix in the user's fork.

**Steps:**
1. Review the diff and commit the compatibility overlay, tests, and this plan with conventional commits.
2. Push `fix/immich-v4-backend` to `origin` (`WildeTechSolutions/ImmichFrame`) and verify the remote branch.
3. Report the issue, fork, branch, tests, and backend deployment result. Do not open or merge an upstream PR without separate confirmation.
