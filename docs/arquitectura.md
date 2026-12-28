# Arquitectura

RPClient es una aplicación WPF para .NET 10. No usa librerías externas; solo las pruebas dependen de xUnit.

## Proyectos

| Proyecto | Responsabilidad |
|---|---|
| `RPClient.Core` | Perfiles, validación, conversión a actividad de Discord y guardado en JSON |
| `RPClient.Discord` | Conexión local con Discord, reconexión, límite de envíos y datos públicos del portal |
| `RPClient.Windows` | Inicio con Windows y una sola copia abierta |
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
2. Al pulsar **Activar** o **Publicar cambios**, `MainViewModel` pasa el perfil a `PresenceService`.
3. `PresenceService` conecta, espera si se ha alcanzado el límite y envía la actividad. Si hay varios cambios seguidos, solo envía el último.
4. Discord responde, y el estado vuelve a la ventana y a la bandeja.

Al cerrar la conexión, Discord retira la presencia.

## Decisiones

- **Cliente propio.** El protocolo local es sencillo, y la versión publicada de `discord-rpc-csharp` no permite cambiar el nombre visible.
- **Publicación explícita.** Con un perfil activo, los cambios esperan a **Publicar cambios** para que nadie vea textos a medias. Al abrir la aplicación se recupera el último perfil *publicado*, no el último editado.
- **El contador se conserva.** Editar un perfil activo no reinicia su tiempo; cambiar de perfil sí.
- **Los rechazos no se repiten.** Si Discord rechaza un perfil, se muestra el motivo y no se reintenta hasta que cambie. Si está cerrado, se reintenta con esperas de hasta 15 segundos.
- **Los archivos no se pierden.** Se escriben en un temporal y se intercambian. Uno dañado se notifica y se deja intacto.
- **Consultas al portal.** El nombre y las imágenes de la aplicación salen de direcciones públicas que Discord no documenta. Si fallan, solo se resiente la vista previa.

## Datos

En `%APPDATA%\RPClient`:

- `settings.json`: aplicaciones guardadas, preferencias y último perfil publicado.
- `profiles\`: un JSON por perfil, con el mismo formato que se usa al exportar. `SchemaVersion` permite cambiarlo en el futuro.

## Límites de Discord

`ProfileValidator` reúne los límites conocidos y de dónde sale cada uno. Dos comportamientos no están documentados, así que la aplicación avisa pero no los bloquea: el grupo puede verse solo con «Jugando», y el tiempo puede no verse con «Compitiendo».

Los tipos «Transmitiendo» y «Estado personalizado» no se ofrecen porque Discord no los admite por el canal local.
