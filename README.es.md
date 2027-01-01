# PersonalLoot

Un mod para Risk of Rain 2, disponible en [Thunderstore](https://thunderstore.io/c/riskofrain2/p/bbauti/PersonalLoot/). [Read it in English](README.md), con imágenes.

En multijugador, cada vez que sale un objeto aparece uno distinto para cada jugador. Cada uno ve y agarra solamente el suyo. Jugando solo no cambia nada.

> **Hecho con IA:** la gran mayor parte de este mod, incluidos el código y esta página, se hizo usando IA.

Todos los jugadores necesitan el mod, en la misma versión. Vale la configuración del host.

## Cómo viene

- Uno abre y paga, y sale un objeto para cada jugador.
- Los objetos son de la misma rareza y, si se puede, distintos entre sí. Los cofres de daño siguen dando daño, y los objetos de jefe no cambian.
- La cantidad es más o menos la de jugar solo: se quitan los cofres y los drops de Sacrificio que el juego agrega por cada jugador extra.
- Quien está muerto no recibe nada.
- En las tiendas triples cada jugador compra una vez, con su dinero. Que uno compre no la cierra para los demás.
- Si alguien se desconecta, lo que no había agarrado queda para todos.

Todo eso se cambia en **Mod Options → PersonalLoot**, dentro del juego, o en `BepInEx/config/bbauti.PersonalLoot.cfg`.

## De dónde sale loot personal

Cada fuente tiene su opción: `Vanilla` (como el juego), `OnePays` (uno paga, uno para cada uno) o `EachPays` (cada uno la abre y paga una vez). `Default` sigue la opción general `Opening`.

| Encendidas | Apagadas |
|---|---|
| Cofres chicos, grandes, camuflados y legendarios | Barriles de equipamiento |
| Cofres de daño, curación y utilidad | Tiendas triples de equipamiento |
| Cofres adaptables | Cajas con llave, oxidadas e incrustadas |
| Santuarios del azar | Envíos del formulario de solicitud |
| Tiendas triples | Relicarios de Concepto y cofres de otros mods |
| Cápsulas lunares | Premios de los Campos del Vacío |
| Cunas y potenciales del Vacío | Premios de las oleadas del Simulacro |
| Bolsas de carroñero | |
| Artefacto de Sacrificio | |
| Jefes | |

Los cubos de Comando y los potenciales también son uno por jugador. Con el mod Quality, sus cofres cuentan como los normales y todos reciben el mismo nivel de calidad.

Siempre quedan como en el juego: impresoras 3D, calderos, chatarreras, distribuidores de objetos temporales, el bazar, lo que tira un jugador al suelo y las recompensas de eventos especiales de los DLC.

Para sumar un cofre de otro mod, escribí su nombre en `Extra chests`. Con `Debug log` encendido, el log muestra el nombre de cada cofre que se abre.

## Imán

Equipamiento nuevo. Atrae los objetos propios, los que no son de nadie, los cubos de Comando y los potenciales. Se deja configurar el radio (150 m), la recarga (20 s), la velocidad, la duración, a qué distancia se detienen (8 m) y qué atrae.

Si está instalado Starstorm 2, su imán (Simple Magnet) deja de salir y aparece este en su lugar, porque el suyo también arrastra los objetos de los demás. Para tener los dos, apagá `Replace Starstorm 2 magnet`. De Starstorm 2 no cambia nada más.

## Para tener en cuenta

- En cofres adaptables, santuarios del azar y bolsas de carroñero, `EachPays` funciona como `OnePays`.
- Con el dinero compartido de ShareSuite, cada compra de `EachPays`, incluidas las tiendas triples, sale del fondo común.
- ShareSuite también puede compartir objetos o ajustar la cantidad de cofres. No lo combines: apagá esas opciones suyas (`…Shared`, `OverridePlayerScaling`, `SacrificeFixEnabled`).
- `Radius`, `Pull speed` y las demás opciones del imán también son las del host.
- Está probado en una sola PC con dos a cuatro jugadores. Falta probarlo por internet y con más de cuatro.

## Licencia

[MIT](LICENSE): podés usar, modificar y compartir el mod si conservás el aviso de autoría.
