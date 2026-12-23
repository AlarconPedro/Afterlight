#!/bin/bash
# Builds Afterlight Multiplayer (LMP-OPM): client + server.
# Needs the .NET SDK 10 and KSP 1.12.5 (KSP_MANAGED = its Managed folder).
set -e
DOTNET="${DOTNET:-dotnet}"
if command -v brew >/dev/null && [ -x "$(brew --prefix dotnet@10 2>/dev/null)/libexec/dotnet" ]; then
  export DOTNET_ROOT="$(brew --prefix dotnet@10)/libexec"; DOTNET="$DOTNET_ROOT/dotnet"
fi
KSP_MANAGED="${KSP_MANAGED:-$HOME/Library/Application Support/Steam/steamapps/common/Kerbal Space Program/KSP.app/Contents/Resources/Data/Managed}"
cd "$(dirname "$0")"
mkdir -p External/KSPLibraries
for f in Assembly-CSharp System.Xml System UnityEngine.AnimationModule UnityEngine.CoreModule UnityEngine.IMGUIModule \
         UnityEngine.ImageConversionModule UnityEngine.InputLegacyModule UnityEngine.PhysicsModule UnityEngine.TextRenderingModule \
         UnityEngine.UI UnityEngine.UnityWebRequestModule UnityEngine mscorlib System.Core; do
  cp -n "$KSP_MANAGED/$f.dll" External/KSPLibraries/ 2>/dev/null || true
done
for p in CachedQuickLz:1.3.1 System.Buffers:4.5.1 System.Memory:4.5.4 System.Numerics.Vectors:4.5.0 System.Runtime.CompilerServices.Unsafe:4.5.3; do
  id=${p%%:*}; v=${p##*:}; l=$(echo "$id" | tr A-Z a-z); d="External/Nuget/$id.$v"
  [ -d "$d" ] || { mkdir -p "$d"; t=$(mktemp); curl -sSL "https://api.nuget.org/v3-flatcontainer/$l/$v/$l.$v.nupkg" -o "$t"; unzip -q -o "$t" -d "$d"; rm -f "$t"; }
done
"$DOTNET" build Server/Server.csproj -c Release -nologo
"$DOTNET" build LmpClient/LmpClient.csproj -c Release -nologo -p:FrameworkPathOverride="$KSP_MANAGED" -p:PostBuildEvent=
echo "Client: LmpClient/bin/Release/LmpClient.dll | Server: Server/bin/Release/"
