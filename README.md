# Hot Laps

**Simulador de vueltas rápidas.**

Simulador de conducción contra el reloj: dos autos (Mazda MX-5 NA 1.6 y BMW M3 E30 Sport Evolution) en dos circuitos
(uno propio y WeatherTech Raceway Laguna Seca). Proyecto final de Simuladores (UAI).
Unity 6.3 LTS, URP, física propia (sin WheelCollider). La explicación de la física está en [COMO_FUNCIONA.pdf](COMO_FUNCIONA.pdf). Cómo se hicieron las pistas: [PRODUCCION.pdf](PRODUCCION.pdf).

## Cómo correrlo

**Versión 0.9** (cambios en [CHANGELOG.md](CHANGELOG.md); el número se ve abajo a la derecha del menú).

**Build:** abrir `Build/Hot Laps.exe`. La primera vez aparece una bienvenida con los controles; la calidad arranca en Media. Arranca en el menú: **Jugar** (auto y circuito), **Validación**, **Controles**,
**Tiempos**, **Opciones**, **Piloto** y **Salir**. En pista el auto arranca retenido en boxes: elegí el setup y tocá **Salir a pista**.

**Desde el editor:** abrir el proyecto con Unity 6.3, la escena `Assets/Scenes/Menu.unity` y darle Play.

| Escena | Contenido | Menú que la regenera |
|---|---|---|
| `Menu.unity` | menú principal y elección de auto y circuito | `HotLaps/Construir menú` |
| `Circuit.unity` | circuito propio (~2 km) | `HotLaps/Construir circuito` |
| `LagunaSeca.unity` | Laguna Seca (3602 m, con desnivel y peralte) | `HotLaps/Construir Laguna Seca` |
| `Validation.unity` | recta de 8 km para validar el auto | `HotLaps/Construir escena de validación` |
| `TestDrive.unity` | plano de prueba con rampa, slalom y círculos | `HotLaps/Construir escena de prueba` |

**Rehacer el build:** `File > Build Profiles > Windows > Build`, con las escenas `Menu`, `Circuit`, `Validation` y
`LagunaSeca` en ese orden (o el menú `HotLaps/Compilar build de Windows`).
Para macOS, con el módulo Mac Build Support (Mono), el menú `HotLaps/Compilar build de macOS`.

**Zips para itch.io:** `Release/HotLaps_v0.9_Windows.zip` y `_Mac.zip` (no están en el repo; el de Mac no se probó); textos, capturas y pasos de subida en
`Release/itch/`.

## Controles

| Acción | Teclado | Joystick |
|---|---|---|
| Acelerar / frenar | W / S | RT / LT |
| Doblar | A / D | stick izquierdo |
| Subir / bajar marcha | E / Q | B / X |
| Freno de mano | Espacio | A |
| Caja automática sí/no | T | — |
| Cámara | C | Y |
| Faros | L | — |
| Mirar atrás (mantener) | B | LB |
| Espejo virtual (cámaras exteriores) | V | — |
| Cámara libre: orbitar / acercar | mouse / rueda | stick derecho |
| Volver a boxes (descarta la vuelta) | Tab | cruz abajo |
| Volver a la pista (invalida la vuelta) | R | Select |
| Reiniciar la vuelta (lanzada) | Retroceso | cruz arriba |
| Cerrar el aviso de vuelta | Enter | — |
| Pausa | Esc | Start |
| Modo foto (en pausa) | P | — |
| Ocultar HUD / fantasma | H / G | — |
| Valores de depuración / piloto automático | F3 / F9 | — |
| Circuito / validación | F1 / F2 | — |

- Arranca con caja automática. La marcha atrás entra con S estando detenido, soltándola y volviéndola a pisar.
- **Cámaras** (en orden con C): cabina, casco (la cabeza se mueve y mira al vértice), capó, paragolpes, techo, exterior,
  rueda trasera, suspensión delantera y libre. En la repetición, C cambia la vista y Esc sale.
- **Modo foto:** arrastrar orbita, la rueda acerca, Q/E cambian la focal, Z/X el diafragma, H oculta la ayuda,
  Enter guarda y P o Esc salen.
- **Opciones:** volumen, motor grabado o sintetizado, sensibilidad, km/h o mph, calidad (Baja, Media, Alta), movimiento de cabeza (0 = apagado),
  campo de visión y posición del asiento (por auto) y trazada recomendada (apagada, solo frenadas, cinta o flechas;
  por defecto flechas cada 3 m: verde acelerar, amarillo mantener, rojo frenar).
- **Pianos:** tienen relieve de 2,1 cm (lomos en el circuito propio, dientes en Laguna) que se siente y suena; los del
  Corkscrew son lisos.
- **Piloto:** hombre o mujer, cinco cascos (tres pintables y dos réplicas), visera clara o espejada y colores del
  casco, el buzo, los guantes y las botas (paleta de 16 o selector libre), con vista previa girando. Vale para los dos autos.
- El volante es opcional (Fase 8 del plan): el juego anda completo con teclado o joystick.

**Prueba del build:** `"Hot Laps.exe" -smoketest` (agregar `-smokequality 0` para Baja) da una vuelta con cada auto en
cada circuito y escribe fps y errores en `smoketest.log`, sin tocar los datos guardados.

Con una RX 5500 XT a 1920×1080: Alta 103–162 fps, Media 143–229 (1 % peor 111–178) y Baja 182–313 (1 % peor 135–210).

## Validación (F2)

El botón **Correr validación** vuelve el auto al inicio con el setup de fábrica y acelera a fondo 120 s con caja
automática (a 4×). Muestra real / simulado / error %. El auto se elige en el menú.

| Auto | | Real | Simulado | Error |
|---|---|---|---|---|
| Mazda MX-5 NA 1.6 | 0–100 km/h | 8,7 s | 8,78 s | +1,0 % |
| | Velocidad máxima | 185 km/h | 188,2 km/h | +1,7 % |
| BMW M3 E30 Sport Evolution | 0–100 km/h | 6,5 s | 6,77 s | +4,2 % |
| | Velocidad máxima | 248 km/h | 248,7 km/h | +0,3 % |

Tolerancia: ± 0,4 s y ± 5 km/h. Lo mismo se comprueba en los tests de PlayMode.

## Dónde quedan los archivos

`Application.persistentDataPath`, en Windows `%USERPROFILE%\AppData\LocalLow\Manuel Vega Fabbro\Hot Laps\`:

- `sesion_AAAA-MM-DD_HH-mm-ss_…\` — una carpeta por sesión:
  - `vueltas.csv`: vuelta, tiempo, sectores, velocidad máxima, válida, setup.
  - `cambios.csv`: cada cambio de setup (hora, vuelta, parámetro, valor anterior y nuevo).
  - `telemetria_vuelta_N.csv`: 20 Hz (velocidad, rpm, marcha, pedales, volante, G).
  - `setups\<id>.json`: cada setup usado en una vuelta.
- `lap_history….json`: récords por auto y circuito, con los mejores sectores (vuelta ideal) y el setup de cada vuelta.
- `Setups\` (y `Setups\e30\`): los setups guardados desde el panel.
- Las fotos del modo foto van a `Capturas/fotos/`, al lado del juego (en macOS, dentro de
  `~/Library/Application Support/Manuel Vega Fabbro/Hot Laps/`).

Los CSV usan punto decimal y coma como separador (`InvariantCulture`), así abren bien en cualquier Windows.

## Si se cierra o falla

El juego guarda un registro en `%USERPROFILE%\AppData\LocalLow\Manuel Vega Fabbro\Hot Laps\Errores\` (errores y,
si no se cerró bien, el `Player.log` de la vez anterior). Pegá esa ruta en la barra del Explorador y mandá el archivo.

## Tests

`Window > General > Test Runner`: EditMode (física pura, banco de aceleración, circuitos, cámaras, sonido, registro) y
PlayMode (autos completos, circuitos, piloto automático, setup, validación y setups extremos).

## Créditos

**Modelos 3D**
- "1990 Mazda Miata NA" (https://sketchfab.com/3d-models/1990-mazda-miata-na-7acee5044310499f85df631b203227b5) by Ricy
  (https://sketchfab.com/ngon_3d), CC BY 4.0 (http://creativecommons.org/licenses/by/4.0/). Modificado.
- "1990 BMW M3 Sport Evolution (E30)"
  (https://sketchfab.com/3d-models/1990-bmw-m3-sport-evolution-e30-99eaf66a49764c13b80bf8145ebefb2d) by OUTPISTON
  (https://sketchfab.com/outpiston), CC BY-NC-SA 4.0 (http://creativecommons.org/licenses/by-nc-sa/4.0/).
  Modificado (sin motor, menos triángulos, ruedas separadas, pintura blanca). Uso no comercial.
- Tribunas, boxes, carpas, carteles y postes: Kenney, Racing Kit 2.0 (www.kenney.nl), CC0.
- Pilotos y cascos (todos CC BY 4.0, http://creativecommons.org/licenses/by/4.0/; modificados: escala, menos
  triángulos, texturas a 1K y pintura por shader; originales en `Tools/modelos/piloto/`):
  - "race driver" by BELAZ (https://sketchfab.com/3d-models/race-driver-e4e97df9865d466c8359fbb23e757308).
  - "The Girl Is A Racing Driver" by BELAZ (https://sketchfab.com/3d-models/a3342805aa1d44808c790d29a0aaadad).
  - "racing Helmet" by nico67 (https://sketchfab.com/3d-models/053c3092297c4054be87e10844d76861).
  - "F1 helmet" by formula models maker (https://sketchfab.com/3d-models/844b6231123c43cd858019422f5a4611).
  - "F1 helmet" by SABLE (https://sketchfab.com/3d-models/6f8b2128689f4dbfaed289eb5dd4b911).
  - "Michael Schumacher 2002 helmet" by Flamestroke (https://sketchfab.com/3d-models/516fd8f9a9e14aa8aeb675c6f2d9bdd4).
  - "Helmet RedBull - Max Verstappen" by Maubian (https://sketchfab.com/3d-models/87eee96938ae415281a8aa8233eefba8).
  - Los cascos de Schumacher y Verstappen reproducen diseños de pilotos reales (con sus patrocinadores) y se usan
    solo con fines académicos.
- Árboles, muros, puentes y edificios de Laguna: generados por código en este proyecto.

**Texturas y cielos:** ambientCG y Poly Haven, todos CC0; autor y link de cada uno en
[Assets/Textures/README.md](Assets/Textures/README.md).

**Sonidos** (detalle en [Tools/audio/fuentes.json](Tools/audio/fuentes.json))
- "Eunos Roadster revving" de Walter_Odington (https://freesound.org/s/18620/), CC0.
- "Mazda MX-5 start and stop, interior" de TurboTheSergal (https://freesound.org/s/523351/), CC BY 4.0
  (http://creativecommons.org/licenses/by/4.0/). Recortado y convertido en loop (ralentí).
- "auto5.wav" (Ford Escort Mk3 1985, 1.6, a fondo) de escortmarius (https://freesound.org/s/141459/), CC0: es el
  motor "Grabado" del MX-5. Los loops del Eunos quedan en el proyecto como alternativa.
- El motor del M3, las cubiertas, la grava, el pasto, el viento y los golpes se generan por código.

**Laguna Seca**
- Trazado, muros, puentes y edificios: © OpenStreetMap contributors (ODbL).
- Relieve y peralte: USGS 3DEP (dominio público).
- Foto aérea del suelo: NAIP, USDA, servida por USGS The National Map (dominio público).
- Logos de los carteles (Wikimedia Commons, dominio público por ser tipografía o forma simple): WeatherTech Raceway
  Laguna Seca, Mazda, Bosch, Yokohama, Yamaha, GoPro y Road & Track. Son marcas registradas de sus dueños y se usan
  solo como referencia del circuito real. Con `useRealBranding` apagado (componente `BrandingSwitch` del objeto
  Branding) se reemplazan por carteles neutros.
- Fotos de referencia (no están en el juego): Wikimedia Commons, con las licencias de
  `TrackData/LagunaSeca/fotos/fuentes.json` (CC BY 2.0, CC BY-SA 2.0/3.0/4.0 y dominio público).

Mazda, BMW y los demás nombres son marcas de sus dueños; este proyecto es académico y no tiene relación con ellos.
