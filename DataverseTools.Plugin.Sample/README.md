# DataverseTools Sample Plugin

This project demonstrates how to build an external tool module.

## Build

```powershell
dotnet build
```

## Load into CLI

Copy the built plugin DLL to `DataverseTools.Cli\bin\<configuration>\net8.0\plugins`.

The command made available by this plugin is:

- `Get-WhoAmI`
