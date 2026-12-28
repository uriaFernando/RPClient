<div align="center">

<img src="docs/images/logo.png" width="96" alt="">

# RPClient

Personaliza tu Rich Presence de Discord desde Windows, sin complicaciones.

[![Release](https://github.com/uriaFernando/RPClient/actions/workflows/release.yml/badge.svg)](https://github.com/uriaFernando/RPClient/actions/workflows/release.yml)

**[Descargar para Windows](https://github.com/uriaFernando/RPClient/releases/latest)**

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/editor-oscuro.png">
  <img src="docs/images/editor-claro.png" width="820" alt="Editor de RPClient: la tarjeta de Discord a la izquierda y las opciones de la parte elegida a la derecha">
</picture>

</div>

La tarjeta es el editor: ves tu actividad de forma parecida a como saldrá en Discord, pulsas la parte que quieras cambiar y al lado aparecen solo sus opciones.

## Qué puedes personalizar

| Parte | Opciones |
|---|---|
| **Actividad** | Jugando, Escuchando, Viendo o Compitiendo, y el nombre visible |
| **Textos** | Detalles y estado, cada uno con un enlace opcional |
| **Imágenes** | Grande y pequeña, desde el portal de Discord o una URL, con texto al pasar el ratón y enlace |
| **Tiempo** | Desde que activas el perfil, desde la conexión, la hora actual o entre dos fechas |
| **Grupo** | Cuántas personas sois y el máximo |
| **Botones** | Hasta dos, con su texto y su enlace |
| **Lista de miembros** | Si se muestra el nombre, los detalles o el estado |

Además:

- **Perfiles** ilimitados, que puedes duplicar, importar y exportar.
- **Bandeja del sistema:** activa, detén o cambia de perfil sin abrir la ventana.
- **Reconexión automática** si Discord se cierra o se reinicia.
- **Inicio con Windows** opcional, con el último perfil ya activo.
- **Tema claro u oscuro**, según el de Windows.

<div align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/bandeja-oscuro.png">
  <img src="docs/images/bandeja-claro.png" width="260" alt="Menú de la bandeja con el interruptor de la presencia y los perfiles">
</picture>
</div>

## Empezar

Necesitas Windows de 64 bits y la aplicación de escritorio de Discord abierta. RPClient se desarrolla y prueba en Windows 11; en Windows 10 no está probado.

1. Descarga **RPClient.exe** de la [última release](https://github.com/uriaFernando/RPClient/releases/latest) y guárdalo donde quieras tenerlo. No necesita instalación ni .NET.
2. Crea una aplicación en el [Developer Portal de Discord](https://discord.com/developers/applications). Su nombre será el que se muestre por defecto.
3. Abre RPClient y pega el **Application ID** de tu aplicación.
4. Rellena la tarjeta y pulsa **Activar**.

El Application ID es público. RPClient nunca pide tu contraseña, un token ni el *Client Secret*.

> [!NOTE]
> El ejecutable no está firmado, así que Windows puede avisar la primera vez que lo abras. Para continuar, pulsa **Más información → Ejecutar de todas formas**.

**Para actualizar**, sal de RPClient desde la bandeja y sustituye el archivo por el nuevo. Tus perfiles se conservan. Si lo mueves de carpeta, vuelve a activar el inicio con Windows en Ajustes.

## Si algo no se ve

| Problema | Qué revisar |
|---|---|
| No aparece la actividad | En los ajustes de privacidad de Discord, activa la opción de compartir tu actividad. Comprueba también que no estás en invisible. |
| No ves tus botones | Es posible que Discord no te muestre los tuyos. Los demás sí los ven. |
| No se ve una imagen del portal | Debe llamarse igual que en **Rich Presence → Art Assets**. Las recién subidas pueden tardar unos minutos. |
| Una imagen por URL deja de verse | Los enlaces a adjuntos de Discord caducan. Usa otro alojamiento o súbela al portal. |
| Los cambios tardan | Discord admite 5 cambios cada 20 segundos. RPClient espera y envía el último. |

## Privacidad

- Sin cuentas, telemetría ni anuncios.
- Tus perfiles y ajustes se guardan en `%APPDATA%\RPClient`, en archivos JSON.
- La presencia se envía a Discord por su conexión local, dentro de tu equipo.
- Por Internet solo consulta el nombre y las imágenes públicas de tu aplicación en Discord, y descarga las imágenes por URL que añadas para mostrarlas en la tarjeta.

Lo que pongas en tu presencia es visible para quien pueda ver tu perfil de Discord.

## Desarrollo

Con el [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) en Windows:

```powershell
git clone https://github.com/uriaFernando/RPClient.git
cd RPClient
dotnet run --project src/RPClient.App
```

- [CONTRIBUTING.md](CONTRIBUTING.md): cómo probar, proponer cambios y publicar versiones.
- [docs/arquitectura.md](docs/arquitectura.md): cómo está organizado el código y por qué.

## Licencia

[MIT](LICENSE). Inspirado en [Discord-CustomRP](https://github.com/maximmax42/Discord-CustomRP), sin compartir código con él.

RPClient es un proyecto independiente, sin relación con Discord Inc.
