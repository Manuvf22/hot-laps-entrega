# Laguna Seca: referencia visual
s = metros desde el inicio de la línea central del juego (meta en s = 100). Fotos en `fotos/NN.jpg`, fuentes en `fotos/fuentes.json`.

## Datos y licencias
- OSM (Overpass, radio ~600 m): `osm/entorno_raw.json`. © OpenStreetMap contributors, ODbL. **No hay árboles ni bosques cargados** ni grava de escape: los robles salen de la foto aérea y la grava de las zonas de tierra del juego.
- Relieve: USGS 3DEP, exportImage, ~5 m/px, 2,4 × 2,6 km (`relieve/dem_3dep.tif`). Dominio público. El servidor da píxeles cuadrados en grados: el área real está en `dem_3dep.json`. Contra los 409 puntos EPQS de la pista, el desvío es de 0,06 m.
- Foto aérea NAIP (USDA, servida por USGS The National Map), ~0,8 × 1,2 m/px: `aerea/naip.jpg`. Dominio público.
- Fotos de Wikimedia Commons, solo como referencia: 00 y 12 PD o CC BY 2.0; 01, 02, 03 CC BY-SA 3.0; 04, 09, 10, 11, 13, 15 CC BY 2.0 / CC BY-SA 2.0 / 4.0 (detalle en `fotos/fuentes.json`).
- Logos (Commons, todos "Public domain", tipografía o forma simple): WeatherTech Raceway Laguna Seca, Mazda (2024), Bosch, Yokohama, Yamaha, GoPro, Road & Track. Están en `logos/` y las fuentes en `logos/fuentes.json`. Son marcas registradas: el interruptor `useRealBranding` los cambia por carteles neutros.

## Qué hay en cada tramo (OSM + NAIP + fotos)
- **Recta principal y meta (s 3400–100):**
  - Muro de concreto con alambrado alto a los dos lados (fotos 05, 12).
  - Tribunas a ~30 m a la izquierda (s 3530–66).
  - Boxes: garaje de 2 pisos y 260 m de largo (s ~3520) y una torre de 5 pisos (s ~108).
  - Pasarela peatonal sobre la pista en s ~156.
  - Asfalto gris claro, con el paddock gris al costado.
- **T1 (s ~350):** quiebre a la izquierda en una cresta; edificios bajos a ~40 m.
- **T2, Andretti Hairpin (s 542–680):**
  - Horquilla izquierda con un escape grande color arena.
  - Pianos rojo y blanco (azul y blanco en la era MotoGP, fotos 13 y 15).
  - Banner Red Bull sobre el muro; muros con alambrado.
- **T3 y T4 (s 868–1214):** derechas rápidas. Pasarela en s ~1050. Tribunas en s ~1212 y 1278. Lomas doradas con robles sueltos.
- **T5 (s 1612):** izquierda en subida con piano rojo y blanco y pintura amarilla (foto 10). Pasarela en s ~1530.
- **Subida al T6 (s 1900–2086):**
  - Puente de la South Perimeter Road sobre la pista en s ~1956.
  - Carteles grandes Shell V-Power, Road & Track, Mazda y Yamaha (foto 11).
  - Banners chicos de Yokohama y Yamaha sobre el muro.
- **Rahal Straight (s 2100–2550):** subida hacia la cima; muro izquierdo con alambrado.
- **Corkscrew (T8 y 8A, s 2554–2656):**
  - Cresta ciega. En la cima, carteles Budweiser, BOSCH y "mazda Laguna Seca" (foto 03).
  - Robles grandes a los costados de la bajada (fotos 00, 01), escape de tierra clara y paredes de neumáticos negros (foto 00).
  - Puente de reticulado rojo y blanco con banner GoPro en la bajada, s ~2724 (fotos 00, 02).
- **Rainey Curve (T9, s 2730–2902):** izquierda larga en bajada. Barreras de concreto tipo New Jersey y paredes de neumáticos.
- **T10 y T11 (s 3078–3432):** T11 es una horquilla izquierda lenta antes de la recta. Escapes de asfalto y tierra; laguna y paddock adentro.

## Colores y materiales
- **Pasto:** seco y dorado (NAIP ~ #B59A6A a #8E7A55), con manchas verde oliva en las hondonadas.
- **Robles:** copa verde oscuro (#3E4A2C) y tronco gris.
- **Escapes:** arena clara (#C8B48C).
- **Concreto:** gris claro (#BDBDB5) con alambrado galvanizado arriba (~2,5 m).
- **Neumáticos:** negros, apilados de a 3 o 4.
- **Carteles de curva:** blancos con número negro (foto 05).
- **Pista:** pianos rojo y blanco de ~1 m por color; bordes con línea blanca.
