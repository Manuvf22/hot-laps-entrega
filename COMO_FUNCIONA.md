# Hot Laps: cómo está hecha la física

Guía para quien programa juegos: qué siente el jugador, cómo está resuelto en el código y qué valor tocar para
cambiarlo. Los fragmentos son versiones resumidas del código real.

**Bloques:**

1. El loop de física
2. El auto
3. Suspensión
4. Neumáticos
5. Motor y transmisión
6. Frenos y ayudas
7. Aire y peso que se mueve
8. Agarre: piso, lluvia y temperatura
9. El circuito
10. La línea de trazada
11. Qué no simula

---

## 1. El loop de física

No se usa `WheelCollider`. Unity pone dos cosas: un `Rigidbody` para la carrocería y los raycasts para encontrar el
piso. Todo lo demás lo calcula el juego y lo aplica con `AddForceAtPosition` en el punto donde apoya cada rueda.

```
void Step(float dt)                    // 200 veces por segundo
{
    ApplySetupToBody();                // masa, centro de masa, inercia
    UpdateSuspension(dt);              // 4 raycasts -> carga de cada rueda
    UpdateWheelFrames();               // velocidad de cada rueda en sus ejes
    SimulateWheels(throttle, brake);   // motor, freno y goma, en 4 subpasos
    ApplyWheelForces();                // AddForceAtPosition por rueda
    ApplyDrag();                       // resistencia del aire
}
```

Las fórmulas están en `Assets/Scripts/Physics`, en clases C# sin `MonoBehaviour`: se prueban con tests sin abrir una
escena. `CarController` solo las conecta.

**Por qué tantos pasos:** una rueda pesa poco y recibe miles de newtons. Con pasos largos su velocidad se pasa de
largo y oscila, y en pantalla se ve como un auto que vibra.

## 2. El auto

Cada auto es un objeto de datos (`CarData`). Lo que el jugador cambia en boxes vive aparte (`CarSetup`) y se lee en
cada paso, así un cambio se siente en el momento.

| | Mazda MX-5 NA 1.6 | BMW M3 E30 Sport Evo |
|---|---|---|
| Masa | 955 kg | 1200 kg |
| Distancia entre ejes | 2,265 m | 2,562 m |
| Peso adelante | 50 % | 52 % |
| Altura del centro de masa | 0,46 m | 0,50 m |
| Torque máximo | 135 Nm | 240 Nm |
| Corte | 7200 rpm | 7250 rpm |

```
rb.mass = Setup.Mass;
rb.centerOfMass  = new Vector3(0, alturaCG, mitadEjes - largo * (1 - pesoAdelante));
rb.inertiaTensor = inerciaBase * (masa / masaBase);   // cuánto cuesta hacerlo girar
```

El centro de masa se fija a mano: si se deja que Unity lo calcule con el collider, el auto se comporta como una caja.

## 3. Suspensión

**Qué se siente:** el auto se agacha al frenar, rola en las curvas y copia los pianos.

Cada rueda tira un raycast hacia abajo. Cuánto se acercó el piso dice cuánto se comprimió el resorte.

```
compresion = recorrido - (hit.distance - radio);
velocidad  = (compresion - anterior) / dt;

carga = pesoEnReposo                  // así cambiar el resorte no cambia la altura
      + resorte * compresion          // empuja más cuanto más comprimido
      + amortiguador * velocidad      // frena el rebote
      + barra;                        // une las dos ruedas del eje
carga = max(0, carga);                // el piso empuja, nunca tira
```

Esa `carga` es el dato más importante del juego: decide cuánto agarra la rueda.

- La goma también cede (200 N/mm en el MX-5), así que se calcula en serie con el resorte.
- En los últimos 2 cm de recorrido hay un tope que crece rápido.
- **Barra estabilizadora:** `K * (compresionIzq - compresionDer)`, sumado a un lado y restado al otro.

**Para tunear:** barra o resorte más duro adelante hace que el auto siga derecho (subviraje); atrás, que se vaya de
cola (sobreviraje).

## 4. Neumáticos

**Qué se siente:** el límite de agarre, el derrape, el bloqueo y las ruedas patinando. Es el corazón del manejo.

La regla: **una goma solo hace fuerza si desliza un poco.** Se miden dos deslizamientos.

### 4.1 Cuánto desliza

```
slipRatio = (omega * radio - vx) / abs(vx);   // acelerar o frenar
slipAngle = atan(-vy / abs(vx));              // doblar
```

- `omega * radio` es lo que recorre la goma al girar; `vx`, lo que avanza el auto. Iguales: 0. Bloqueada: −1.
- `slipAngle` es el ángulo entre hacia dónde apunta la rueda y hacia dónde va.

### 4.2 La curva de agarre

La fuerza sale de una curva conocida como **fórmula de Pacejka**. En términos de juego es una curva de respuesta con
cuatro perillas.

```
float Curva(float b, float c, float e, float x)
{
    float bx = b * x;
    return Sin(c * Atan(bx - e * (bx - Atan(bx))));
}
```

| Perilla | Qué cambia en el manejo | Longitudinal | Lateral |
|---|---|---|---|
| B | qué tan rápido responde | 10 | 9 |
| C | la forma general | 1,65 | 1,30 |
| E | qué tan redondo es el pico | 0,97 | −0,5 |

La altura de la curva depende de la carga:

```
fuerzaMax = agarre * carga * (1 - 0.08f * (carga - cargaNormal) / cargaNormal);
```

Más carga da más fuerza, pero cada vez rinde menos. Por eso mover peso a una rueda le quita agarre total al eje.

### 4.3 Frenar y doblar a la vez

Hay un solo presupuesto de agarre para las dos cosas. Se combinan los deslizamientos y se reparte.

```
float kn = slipRatio / picoLong;
float an = slipAngle / picoLat;
float total = Sqrt(kn * kn + an * an);        // 1 = límite; más de 1, derrapa

fx = fuerzaMax * CurvaLong(total * picoLong) * kn / total;
fy = fuerzaMax * CurvaLat (total * picoLat)  * an / total;
```

Con esto sale solo que frenando a fondo el auto casi no dobla. El mismo `total` dispara el chillido de las gomas y la
vibración del mando.

### 4.4 El giro de la rueda

```
omega += dt * (torqueMotor - radio * fx) / inercia;
// freno y rodadura llevan omega hacia 0, pero nunca la hacen girar al revés
```

### 4.5 El auto quieto

Es el problema clásico: con `vx` cerca de 0 se divide por casi nada y el auto tiembla. Se resuelve así:

```
// El deslizamiento no salta: se acerca de a poco, como una goma que se deforma
slip = (slip + dt * velDeslizamiento / largo) / (1 + dt * abs(vx) / largo);
```

No divide por la velocidad y es estable con cualquier `dt`. El `largo` es 0,30 m hacia adelante y 0,40 m de costado.
Debajo de 3 m/s se suma amortiguación para que el auto frene y quede quieto.

## 5. Motor y transmisión

**La cadena:** motor → embrague → caja → relación final → diferencial → ruedas traseras.

```
torqueMotor = acelerador * curva(rpm) - (1 - acelerador) * (20 + 0.004f * rpm);
torqueRuedas = torqueEmbrague * marcha * relacionFinal * 0.92f;
```

- **Curva de torque:** una tabla de puntos por auto, con interpolación lineal. Es lo que le da carácter a cada motor.
- **Embrague:** desliza hasta un máximo (220 Nm en el MX-5) y se traba cuando motor y caja giran igual.
- **Cambios:** tardan 0,25 s. Al rebajar el juego da un golpe de acelerador para no bloquear las traseras.
- **Autoblocante:** pasa torque de la rueda que gira más a la que gira menos.

```
pase = bloqueo * inercia * (omegaIzq - omegaDer) / (2 * dt);
izq = torque / 2 - pase;
der = torque / 2 + pase;
```

**Para tunear:** con diferencial abierto una rueda patina sola al salir de la curva; con más bloqueo tracciona mejor
pero cuesta doblar.

## 6. Frenos y ayudas

```
torqueFreno = frenoTotal * pedal * repartoDelEje / 2;       // 65 % adelante

if (abs && slipRatio < -0.15f)                              // ABS: suelta de a poco
    torqueFreno *= 1 - Clamp01((-0.15f - slipRatio) / 0.10f);

if (tc && slipTrasero > 0.15f)                              // control de tracción
    acelerador *= 1 - Clamp01((slipTrasero - 0.15f) / 0.10f);
```

Las ayudas no tocan la física del auto: solo recortan lo que pide el jugador.

**Discos:** se calientan con `torqueFreno * omega` y se enfrían con el aire. Desde 500 °C el freno rinde menos, hasta
la mitad a 700 °C.

## 7. Aire y peso que se mueve

```
resistencia = 0.5f * 1.2f * areaFrontal * velocidad * velocidad;
rb.AddForce(-velocidad.normalized * resistencia);
```

Crece con el cuadrado de la velocidad y es lo que fija la máxima.

**La transferencia de peso no está programada.** Sale sola porque las fuerzas se aplican en el piso y el centro de
masa está más arriba: el `Rigidbody` cabecea y rola, los resortes se comprimen y cambia la carga de cada rueda.

## 8. Agarre: piso, lluvia y temperatura

Todo termina en un multiplicador por rueda:

```
agarre = superficie * compuesto(agua) * aquaplaning * temperatura * desgaste * suciedad;
```

| Superficie | Multiplicador |
|---|---|
| Asfalto | 1,00 |
| Piano | 0,95 |
| Tierra | 0,65 |
| Pasto | 0,55 |

- **Compuestos:** slick 1,00 en seco y 0,45 inundado; lluvia 0,88 en seco y 0,70 inundado.
- **Aquaplaning:** con mucha agua y sobre 22 m/s (slick), 30 (intermedia) o 38 (lluvia), la rueda flota.
- **Temperatura:** hay un punto óptimo (70, 60 y 45 °C). La goma se calienta al deslizar y se enfría con el aire.
- **Desgaste:** según la energía gastada en fricción; una goma acabada pierde 12 %.
- **Suciedad:** salir de la pista ensucia en 30 m y el asfalto limpia en 400 m.
- **Agua:** la pista se divide en celdas de 10 × 1,5 m que se mojan con lluvia y se secan donde pasan las ruedas.

## 9. El circuito

La pista es una línea central cerrada con un punto por metro. Cada punto guarda posición, dirección y **curvatura**
(cuánto cambia el rumbo por metro). Con esa lista se genera la malla, se cronometra y se calcula la trazada.

Los pianos son relieve real de 2,1 cm: el raycast los toca y la suspensión los siente, sin ninguna fuerza inventada.

## 10. La línea de trazada

Son dos cálculos separados: **por dónde ir** y **a qué velocidad**.

### 10.1 Por dónde

Cada punto de la línea central se puede correr `n` metros hacia un costado, sin salirse de la pista. Se busca el
conjunto de `n` que haga que la línea doble lo menos posible.

```
repetir hasta que casi no cambie:
    para cada punto i:
        n[i] = posición que deja más derecha la línea con sus vecinos
        n[i] = Clamp(n[i], -limite, limite);      // no salirse de la pista
```

Es como estirar una soga dentro del asfalto. Primero se resuelve con puntos cada 16 m, después cada 8 y 4 para
afinar. Nadie dibuja la trazada: sale sola que **abre, toca el vértice y sale abierta**.

### 10.2 A qué velocidad

Tres pasadas sobre la lista de puntos:

```
// 1. Límite de cada curva
limite[i] = Sqrt(agarre * 9.81f / curvatura[i]);

// 2. Hacia adelante: no se puede acelerar de golpe
v = min(limite[i], Sqrt(v * v + 2 * aceleracion(v) * paso));

// 3. Hacia atrás: hay que llegar a frenar
v = min(v_previa[i], Sqrt(v * v + 2 * agarre * 9.81f * paso));
```

La tercera pasada es la que dice dónde empezar a frenar.

### 10.3 Los colores

Lo que se ve depende de la velocidad del jugador, no solo de la pista:

```
exceso = velocidadDelAuto - velocidadRecomendada[i];
color = exceso >  1.5f ? rojo       // frená
      : exceso > -1.5f ? amarillo   // vas bien
      :                  verde;     // acelerá
```

Con pista mojada se recalcula con menos agarre. Después de tres vueltas rápidas la línea pasa a mostrar solo las
frenadas.

## 11. Qué no simula

- Los dos autos usan el mismo modelo de neumático, con valores estimados.
- No hay geometría de suspensión (caída, convergencia) ni presión de gomas.
- El aire solo frena: no hay carga aerodinámica.
- La trazada no es la vuelta perfecta: no mira el motor, y usa la aceleración del MX-5 también para el E30.

## Validación

Tests automáticos y una escena que mide el auto y lo compara con el real:

| | 0–100 real / en el juego | Máxima real / en el juego |
|---|---|---|
| MX-5 | 8,7 s / 8,78 s | 185 / 188,2 km/h |
| M3 E30 | 6,5 s / 6,77 s | 248 / 248,7 km/h |
