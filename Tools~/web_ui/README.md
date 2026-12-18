# Web UI Toolkit tools

- uitk.js converts UXML and USS, reads texture information, and renders snapshots in the browser. Set globalThis.BMC_UITK_CONFIG before loading it to provide assetPrefix, uitDir, fontUrl, fontFamily and textureEndpoint.
- preview_assets.py exposes a project-specific set of read and write roots, a web folder, and listing and texture configuration passed by the caller.
- check_classes.py takes --project-root and --config. The JSON has previewDir, previewFiles, uitDir, codeDirs, frameworkGlobs, allowFile and snapshotDir. Paths are relative to the project root unless absolute. The scanner reports command status without writing files unless --json is supplied.
