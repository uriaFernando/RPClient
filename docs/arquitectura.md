# Arquitectura

RPClient es una aplicación WPF para .NET 10. No usa librerías externas; solo las pruebas dependen de xUnit.

## Proyectos

| Proyecto | Responsabilidad |
|---|---|
| `RPClient.Core` | Perfiles, validación, datos en vivo, reglas, conversión a actividad de Discord y guardado en JSON |
| `RPClient.Discord` | Conexión local con Discord, reconexión, límite de envíos y datos públicos del portal |
| `RPClient.Windows` | Inicio con Windows, una sola copia abierta y lectura de la música, los programas y el uso del equipo |
| `RPClient.App` | Interfaz, bandeja y modelos de vista |
| `RPClient.Tests` | Pruebas de los cuatro anteriores con un Discord simulado |

```mermaid
flowchart LR
    App[RPClient.App] --> Core[RPClient.Core]
    App --> Discord[RPClient.Discord]
    App --> Windows[RPClient.Windows]
    Discord --> Core
    Discord <-->|canal local| Cliente[Discord de escritorio]
    Discord -->|HTTPS| Portal[Datos públicos de la aplicación]
```

## De la tarjeta a Discord

1. `EditorViewModel` edita un `PresenceProfile` y muestra los avisos de `ProfileValidator`.
2. Al pulsar **Activar** o **Publicar cambios**, `MainViewModel` pasa el perfil a `LivePresence`.
3. `LivePresence` decide cada segundo qué se muestra y solo avisa a `PresenceService` si el resultado cambia:
   - la primera regla que se cumple elige el perfil; si no hay ninguna, se usa el que activó el usuario;
   - `ProfileRenderer` elige la alternativa que toca y sustituye los datos en vivo.
4. `PresenceService` conecta, espera si se ha alcanzado el límite y envía la actividad. Si hay varios cambios seguidos, solo envía el último.
5. Discord responde, y el estado vuelve a la ventana y a la bandeja.

Al cerrar la conexión, Discord retira la presencia.

## Decisiones

- **Poco peso.** Sin contar .NET, la aplicación ocupa menos de 1 MB. Por eso `MediaSession` y `NotifyIcon` llaman directamente a Windows: la librería oficial para leer la música pesa 25 MB, y WinForms, que trae el icono de la bandeja, otro tanto.
- **La ventana se crea y se destruye.** En la bandeja no existe, y al cerrarla se devuelve la memoria a Windows. Se dibuja sin la tarjeta gráfica porque su controlador ocupa más que la propia ventana.
- **Idioma.** Los textos están en `Texts.resx` (inglés) y `Texts.es.resx`. Al cambiar de idioma se vuelve a crear la ventana. Los datos en vivo tienen nombre en los dos idiomas, y ambos valen siempre para que los perfiles guardados sigan funcionando.
- **Cliente propio.** El protocolo local es sencillo, y la versión publicada de `discord-rpc-csharp` no permite cambiar el nombre visible.
- **Publicación explícita.** Con un perfil activo, los cambios esperan a **Publicar cambios** para que nadie vea textos a medias. Al abrir la aplicación se recupera el último perfil *publicado*, no el último editado.
- **Lo elegido a mano manda.** Si activas un perfil mientras se cumple una regla, se queda hasta que se cumpla otra o deje de cumplirse esa. Las que se cumplan en los primeros 4 segundos cuentan como ya cumplidas, porque la música tarda un instante en leerse.
- **Se lee lo justo.** `LiveNeeds` indica qué datos hacen falta. Con la ventana oculta solo se leen los que usan el perfil o las reglas.
- **Un dato sin valor no deja huecos.** Si ninguno de los datos de un texto tiene valor, el texto no se envía; la tarjeta lo enseña atenuado.
- **La carátula se busca fuera.** Windows entrega la imagen del reproductor, pero Discord necesita una dirección pública. `SongCatalog` busca la canción en Deezer, comprueba que coincidan título y artista y recuerda el resultado. Prefiere no mostrar carátula a mostrar una equivocada.
- **El reproductor se deduce.** Windows dice qué programa suena, pero no en qué web. `PlayerDetector` busca la canción en los títulos de las ventanas y recuerda lo último que vio, porque solo se conoce el de la pestaña activa.
- **Los vídeos se distinguen por indicios.** Los navegadores le dicen a Windows que todo es música, así que `PlayerDetector.MayBeVideo` mira la plataforma y si la página indica un álbum. La plataforma solo cuenta si se ha reconocido, no si se supone, y sin artista ni siquiera se supone: así Netflix no pasa por YouTube Music. En los demás programas basta con el tipo que declaran, salvo en las aplicaciones de vídeo conocidas. Con «Solo si es una canción», `SongCatalog` busca lo dudoso en Deezer y descarta lo que no está o dura mucho más.
- **Las versiones nuevas solo se avisan.** `UpdateChecker` consulta la última release una vez al día. Las compilaciones de desarrollo no lo hacen.
- **Los enlaces exactos dependen de la plataforma.** Los de Spotify salen de ListenBrainz. YouTube exige una clave de desarrollador, así que se enlaza su buscador.
- **Margen entre canciones.** La música cuenta como parada a los 4 segundos, para que la presencia no parpadee entre una y otra.
- **Esperar a una regla.** Con «Nada» como alternativa, activar un perfil que tiene una regla no lo muestra: empieza a esperarla.
- **El contador se conserva.** Editar un perfil activo no reinicia su tiempo; cambiar de perfil sí.
- **Los rechazos no se repiten.** Si Discord rechaza un perfil, se muestra el motivo y no se reintenta hasta que cambie. Si está cerrado, se reintenta con esperas de hasta 15 segundos.
- **Los archivos no se pierden.** Se escriben en un temporal y se intercambian. Uno dañado se notifica y se deja intacto.
- **Consultas al portal.** El nombre y las imágenes de la aplicación salen de direcciones públicas que Discord no documenta. Si fallan, solo se resiente la vista previa.

## Datos

En `%APPDATA%\RPClient`:

- `settings.json`: aplicaciones guardadas, reglas, atajos, preferencias y último perfil publicado.
- `profiles\`: un JSON por perfil, con el mismo formato que se usa al exportar. `SchemaVersion` permite cambiarlo en el futuro.

## Límites de Discord

**Orden de las actividades.** El mensaje que admite Discord no tiene ningún campo de prioridad. Según el código de su cliente web (diciembre de 2026, sin documentar), ordena por tipo (Compitiendo, Transmitiendo, Jugando y el resto), después pone antes las que tienen contenido y por último la más reciente. De varias «Jugando» solo muestra la primera. Por eso el editor explica qué supone cada tipo en lugar de ofrecer una prioridad.

`ProfileValidator` reúne los límites conocidos y de dónde sale cada uno. Dos comportamientos no están documentados, así que la aplicación avisa pero no los bloquea: el grupo puede verse solo con «Jugando», y el tiempo puede no verse con «Compitiendo».

Los tipos «Transmitiendo» y «Estado personalizado» no se ofrecen porque Discord no los admite por el canal local.
