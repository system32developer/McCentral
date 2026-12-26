# McCentral: diseño

## Para qué
Levantar servidores de Minecraft en tu PC sin preparar nada a mano: elegir software y versión, un clic y funciona. Los servidores se agrupan en proyectos (MistiRP: Proxy, Lobby, Survival). Sirve además como entorno de pruebas para desarrollar plugins con Claude.

## Fuera de alcance
- Spigot como software de servidor (no hay BuildTools). Tampoco Forge.
- Linux, macOS, hosting remoto, panel web.
- Cuentas de usuario y uso multiusuario.

## Enfoques considerados
| Opción | A favor | En contra |
|---|---|---|
| C# + Avalonia, Native AOT (elegida) | Diseño moderno, componentes, bandeja del sistema, poco trabajo | 40-60 MB |
| Rust + Slint | Más ligero | Muchos componentes a mano |
| C# + WPF | Simple | No compila a nativo, unos 150 MB |

## Base técnica
- .NET 8, Avalonia, Native AOT, solo Windows x64. JSON con source generators (requisito de AOT).
- Velopack: `Setup.exe` sin asistente, instalación por usuario, acceso directo, desinstalación desde "Aplicaciones", actualizaciones desde GitHub Releases.
- Repo público `system32developer/McCentral`. Commits con tu cuenta, sin coautor, uno por versión completa.
- Datos en `%USERPROFILE%\McCentral\` (proyectos, servidores, Java, presets, ajustes en JSON), fuera de la carpeta de instalación para que actualizar o desinstalar no los toque.

## Pantallas

Arranque: ventana pequeña sin bordes (logo de bloque de césped propio y estado: "Buscando actualizaciones...", "Actualizando...", "Iniciando..."). Si hay actualización, se descarga, se aplica y la app reinicia. Sin internet, abre igual. Después la ventana crece a la principal.

```
+-------------+----------------------------------------------------+
| McCentral   | MistiRP                    [+ Servidor] [▶ Todos] |
|             +----------------------------------------------------+
| ▸ MistiRP   | ● Proxy     Velocity 3.x    0/500   [■] [↻] [⋮]    |
| ▸ Pruebas   | ● Lobby     Paper 1.21.x    3/20    [■] [↻] [⋮]    |
|             | ○ Survival  Paper 1.21.x    -       [▶]     [⋮]    |
| + Proyecto  |                                                    |
| ⚙ Ajustes   |                                                    |
+-------------+----------------------------------------------------+
```

Al abrir un servidor hay pestañas con icono: Consola, Jugadores, Plugins (Mods en Fabric y NeoForge), Configuración. Arriba: prender, apagar, reiniciar, abrir carpeta.

- Tema oscuro, colores planos, iconos Lucide, sin texto decorativo. El diseño se trabaja con las skills de UI.
- Interfaz en español, código en inglés.

## Funciones

**Proyectos y servidores.** Crear servidor: nombre, software (Paper, Fabric, NeoForge, Velocity), versión, RAM, preset. El EULA de Minecraft se acepta automáticamente. El puerto libre se asigna solo.

**Flags de Java.** Flags de Aikar en Paper, Fabric y NeoForge; en Velocity, las que recomienda PaperMC para proxies.

**Descargas.** Paper y Velocity desde `fill.papermc.io/v3` (con User-Agent propio), Fabric desde `meta.fabricmc.net`, NeoForge desde `maven.neoforged.net` (su instalador se ejecuta solo, con el Java correcto).

**Selector de versiones.** La lista se carga sola según el software, con la última estable ya elegida; las versiones beta se muestran con un interruptor. El build o loader más reciente se elige solo y se puede cambiar. Cambiar la versión de un servidor existente avisa antes y no toca los mundos.

**Java.** La versión requerida sale del manifiesto de Mojang. Si no está, se descarga Temurin (Adoptium) a la carpeta de datos. No toca el PATH ni el Java del sistema.

**Red del proyecto.** Si hay un Velocity, los Paper del proyecto se pueden conectar con un clic: registra los servidores en `velocity.toml` y configura el secreto de reenvío. Para Fabric y NeoForge no se configura reenvío.

**Consola.** Colores ANSI y códigos `§`, campo para enviar comandos, historial con flechas, búsqueda, límite de líneas en memoria.

**Jugadores.** Conectados (leídos del log), con acciones: op, deop, kick, ban, whitelist.

**Plugins y mods.** Buscador con instalar, actualizar y quitar. Paper y Velocity solo muestran plugins. Fabric y NeoForge solo muestran mods compatibles con su versión de Minecraft y su loader, nunca plugins (las fuentes sin ese filtro no aparecen como buscador).
- Modrinth (plugins y mods).
- SpigotMC vía Spiget, solo Paper; los recursos externos o de pago abren su página.
- GitHub: pegas la URL del repo y eliges el `.jar` de un release.
- URL directa y arrastrar un `.jar`.
- BuiltByBit: con tu token, lista lo que tu cuenta tiene. Falta confirmar que su API permita bajar el archivo; si no, abre la página de descarga y McCentral recoge el `.jar` con un clic.

**Configuración del servidor.** RAM, puerto, versión, opciones comunes de `server.properties` (tipo de mundo, semilla, modo, dificultad, online-mode), ops y whitelist.

**Presets.** Guardan RAM, ops, whitelist, tipo de mundo, semilla, propiedades y lista de plugins. Se crean desde un servidor existente o desde cero.

**Quitar y eliminar.** "Quitar" oculta el servidor y conserva los archivos; se restaura desde Ajustes. "Eliminar permanentemente" borra la carpeta, con confirmación y solo con el servidor apagado. Igual para proyectos.

**Bandeja.** Cerrar la ventana manda a la bandeja. El menú tiene Abrir y Salir. Salir apaga los servidores con `stop` y espera a que guarden.

**Ajustes** (secciones con icono): General (iniciar con Windows, abrir minimizado, cerrar a la bandeja), Java, Cuentas (tokens de GitHub y BuiltByBit, cifrados con DPAPI), Claude, Actualizaciones, Eliminados.

**Conector para Claude.** `McCentral.exe mcp` es un servidor MCP por stdio que habla con la app abierta por un named pipe (si está cerrada, la abre en la bandeja). Ajustes > Claude tiene un botón que lo registra en Claude Code. Herramientas: listar proyectos y servidores, crear servidor, prender, apagar, reiniciar, leer consola, enviar comando, instalar un `.jar` local en un servidor, listar plugins. No expone eliminación permanente. Así otra sesión puede compilar un plugin, instalarlo en el Lobby, reiniciar y revisar la consola.

**Desarrollo.** Un servidor puede vigilar una ruta de compilación (`build/libs/*.jar`): cuando cambia, copia el jar y ofrece reiniciar. Botón para abrir la carpeta en IntelliJ o VS Code si están instalados.

## Errores
- Descarga verificada con hash cuando la fuente lo da; si falla, no se deja un archivo a medias.
- Puerto ocupado, falta de RAM o caída del servidor: mensaje claro y la consola conserva la salida.
- Si McCentral se cierra de golpe, los procesos de servidor se cierran con él (Job Object) para no dejar mundos bloqueados.

## Pruebas
Proyecto de pruebas para: elección de versión de Java, parseo de ANSI, lectura de jugadores del log, edición de `server.properties` y `velocity.toml`, borrado. Antes de cada release, instalar el `Setup.exe` y arrancar un servidor real.

## Cambios sobre este diseño
- BuiltByBit: la descarga por API exige OAuth2; se descarga desde el navegador y McCentral recoge el .jar. Por eso no hay sección de tokens.

## Entregas
1. Instalador, arranque con actualizador, proyectos, Paper/Fabric/NeoForge/Velocity, Java automático, consola.
2. Configuración, jugadores, presets, red Velocity, ajustes y bandeja.
3. Gestor de plugins con todas las fuentes.
4. Conector para Claude y herramientas de desarrollo.
