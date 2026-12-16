# Cómo subir Hot Laps a itch.io

**Antes de empezar:** la página va **restringida** y **sin pagos ni donaciones**. La licencia del modelo del BMW
(CC BY-NC-SA 4.0) no permite uso comercial, y el juego tiene logos reales y cascos de pilotos reales.

## Crear la página
1. Entrá a https://itch.io e iniciá sesión (si no tenés cuenta, creala).
2. Menú de tu usuario → **Upload new project**.
3. Completá:
   - **Title:** Hot Laps
   - **Short description:** Simulador de vueltas rápidas
   - **Classification:** Games
   - **Kind of project:** Downloadable
   - **Release status:** In development
   - **Pricing:** **No payments** (no elijas "$0 or donate")
4. **Uploads → Upload files:** elegí `Release/HotLaps_v0.9_Windows.zip` y marcá el ícono de **Windows**.
   Después subí `Release/HotLaps_v0.9_Mac.zip` y marcá solo el de **macOS**.
5. **Description:** pegá el contenido de `descripcion.md`.
6. **Cover image:** `portada_630x500.png`. **Screenshots:** las `captura_*.png` y `vuelta.gif`.
7. **Visibility & access:** **Restricted**. Para que entren tus amigos elegí una de las dos:
   - una **contraseña** que les pasás junto con el link, o
   - **claves de descarga** (Dashboard del proyecto → *Distribute* → *Download keys*), una por persona.
8. **Save & view page** y probá la descarga como si fueras otra persona (ventana privada).

## Actualizar con butler
butler es la herramienta oficial de itch.io para subir versiones sin usar la web: https://itch.io/docs/butler/

1. Descargalo de esa página, descomprimilo y abrí PowerShell en esa carpeta.
2. Una sola vez:

```powershell
.\butler.exe login
```

3. Descomprimí el zip nuevo en una carpeta (o usá la del build) y subila, cambiando `TU_USUARIO` y la versión:

```powershell
.\butler.exe push "C:\ruta\a\la\carpeta\HotLaps" TU_USUARIO/hot-laps:windows --userversion 0.9.1
```

4. Para ver cómo quedó:

```powershell
.\butler.exe status TU_USUARIO/hot-laps:windows
```

Para Mac es igual, con el canal `:mac` y la carpeta que contiene `Hot Laps.app`.

butler sube solo lo que cambió, así que las actualizaciones son mucho más rápidas que volver a subir el zip.
