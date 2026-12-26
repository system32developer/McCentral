# McCentral v1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans.

**Goal:** Instalador, arranque con actualizador, proyectos, servidores Paper/Fabric/NeoForge/Velocity, Java automático y consola.

**Architecture:** Un proyecto Avalonia. `Core/` no depende de la UI y se prueba con xunit; las vistas usan code-behind sin bindings por reflexión (Native AOT).

**Tech Stack:** .NET 8, Avalonia 12.2.2, Velopack 1.2.161, xunit 2.9.3. Iconos Lucide como geometrías propias (el paquete existente exige .NET 10).

**Spec:** `docs/superpowers/specs/2026-12-26-mccentral-design.md`

## Global Constraints
- Solo Windows x64. Interfaz en español, código en inglés. Tema oscuro, colores planos, sin texto decorativo.
- Datos en `%USERPROFILE%\McCentral\` (variable `MCCENTRAL_HOME` la cambia en pruebas).
- Un solo commit para la versión completa, con la cuenta `system32developer`, sin coautor.

## Review Focus
- Sin internet: la app abre y arranca servidores ya instalados.
- Descarga cortada: no queda un jar a medias que se tome como válido.
- Nombre con caracteres no válidos o repetido: carpeta segura y única.
- Borrado permanente: nunca fuera de la carpeta de datos, nunca con el servidor prendido.
- Cerrar McCentral con servidores prendidos: se detienen con `stop`.

## Tasks
- [x] 1. `Core/Models.cs`, `Core/Store.cs`: `AddProject`, `AddServer`, `SetRemoved`, `DeletePermanently`, `Save`. Pruebas: carpeta segura y única, quitar conserva archivos, borrar los elimina, persistencia.
- [x] 2. `Core/Catalog.cs`: versiones por software, build/loader más reciente, Java requerido. Pruebas: orden de versiones y mapeo NeoForge (`21.1.x` es 1.21.1, `26.4.1.x` es 26.4.1).
- [x] 3. `Core/Downloads.cs`, `Core/Java.cs`, `Core/Installer.cs`: descarga a `.part` con hash, Temurin, preparar carpeta, EULA, puerto libre.
- [x] 4. `Core/ServerProcess.cs`, `Core/Ansi.cs`: estados, stdin, detener, Job Object. Pruebas: colores ANSI y `§`.
- [x] 5. UI: ventana principal, proyectos, filas de servidor, consola, crear servidor, quitar/eliminar.
- [x] 6. Splash, actualizador, bandeja al cerrar, icono, `vpk pack`, prueba con un servidor real, repo público y release `v0.1.0`.
