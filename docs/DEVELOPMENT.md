# Building MasterPlanner

Run the following commands from the repository root. Use Windows PowerShell 5.1 or the supplied CMD wrappers, with a .NET 10 SDK and
Melvor Idle 2 from Steam. Obtain Melvor Mod Loader from its
[Nexus Mods file page](https://www.nexusmods.com/melvoridle2/mods/2?tab=files).

The build references `GamesByMalcs.Melvor2.dll` and `GodotSharp.dll` under
`GameData`, and `MelvorModLoader.dll` under `LoaderDir`. The default paths
are derived from the Steam installation at `GameDir`. To use another
installation or an extracted loader archive, pass MSBuild property overrides.

```powershell
.\scripts\build.cmd '-p:GameDir=D:\Games\Melvor Idle 2' '-p:LoaderDir=D:\Dependencies\MelvorModLoader'
.\scripts\test.cmd
.\scripts\package.cmd
```

The default build version is defined in `Directory.Build.props`. The local archive is `artifacts/MasterPlanner-Release.zip`. For a versioned
archive, build with the intended version and pass the same value to packaging.

```powershell
.\scripts\build.cmd -p:Version=0.4.0
.\scripts\package.cmd -Version 0.4.0
```

Both archives contain four files under `mods/MasterPlanner/`:
`MasterPlanner.dll`, `MasterPlanner.Core.dll`, `LICENSE`, and `LICENSE-EXCEPTION`.
