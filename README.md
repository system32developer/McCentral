# McCentral

Servidores de Minecraft (Paper, Fabric, NeoForge, Velocity) en tu PC, agrupados por proyectos. Solo Windows.

Al crear un servidor, McCentral acepta por ti el [EULA de Minecraft](https://aka.ms/MinecraftEULA).

Instalar: descarga `McCentral-win-Setup.exe` desde [Releases](https://github.com/system32developer/McCentral/releases/latest).

Claude Code: en Ajustes > Claude, "Conectar con Claude Code". Una sesión puede crear y encender servidores, leer la consola e instalar tu `.jar` recién compilado. No puede borrar nada.

Compilar: `dotnet publish src/McCentral -c Release -r win-x64 -o publish` (requiere .NET 8 y las herramientas de C++ de Visual Studio).
