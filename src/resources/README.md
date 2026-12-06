# Native Application Manifests

This directory contains development and shell registration manifests for Clickra components:

- `AppxManifest.xml`: Local development / sparse package identity manifest.
- `ClickraShell.dll.manifest`: Native COM server registration manifest for the Windows 11 shell extension.

> **Note**: All icon and visual assets are located in `assets/` and compiled by `IconGen` into `obj/icons/`. No image binaries are stored in this directory.
