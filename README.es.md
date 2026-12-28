<div align="center">

<img src="docs/images/logo.png" width="96" alt="">

# RPClient

Personaliza tu Rich Presence de Discord desde Windows, sin complicaciones.

[![Release](https://github.com/uriaFernando/RPClient/actions/workflows/release.yml/badge.svg)](https://github.com/uriaFernando/RPClient/actions/workflows/release.yml)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=uriaFernando_RPClient&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=uriaFernando_RPClient)

[English](README.md) · **Español**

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
| **Tiempo** | Desde que activas el perfil, desde la conexión, la hora actual, lo que dura la canción o entre dos fechas |
| **Grupo** | Cuántas personas sois y el máximo |
| **Botones** | Hasta dos, con su texto y su enlace |
| **Lista de miembros** | Si se muestra el nombre, los detalles o el estado |

## Lo que cambia solo

- **Datos en vivo:** pulsa **Insertar dato en vivo** en cualquier texto para añadir la canción, el artista, el programa en uso, la hora, los días que faltan para una fecha o el uso del equipo.
- **Música:** crea un **Nuevo perfil de música** desde el menú de perfiles y mostrará lo que suene, con su carátula, su progreso, el logo del reproductor y un enlace a la canción.
- **Imágenes y enlaces en vivo:** cualquier imagen puede cambiar por la carátula o por el logo del reproductor mientras suena música, y los enlaces y botones también admiten datos en vivo. Funciona con los reproductores que aparecen en los controles multimedia de Windows.
- **Alternativas:** añade varios textos o imágenes a la misma parte y se irán turnando.
- **Reglas:** en **Automático**, elige qué perfil se muestra cuando abres un programa, suena música, no usas el equipo o es cierta hora. También pueden no mostrar nada, o hacer que tu perfil solo se vea mientras se cumplan.

<div align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/automatico-oscuro.png">
  <img src="docs/images/automatico-claro.png" width="720" alt="Pantalla Automático con tres reglas: sin usar el equipo no se muestra nada, con música se muestra el perfil Música y con OneNote abierto, el perfil Estudiando">
</picture>
</div>

## Y además

- **Atajos de teclado** para activar, detener o pasar al siguiente perfil desde cualquier programa.
- **Perfiles** ilimitados, que puedes duplicar, importar y exportar.
- **Bandeja del sistema:** activa, detén o cambia de perfil sin abrir la ventana.
- **Reconexión automática** si Discord se cierra o se reinicia.
- **Inicio con Windows** opcional, con el último perfil ya activo.
- **Tema claro u oscuro**, según el de Windows.
- **En español y en inglés**, según el idioma de Windows o el que elijas en Ajustes.

<div align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/bandeja-oscuro.png">
  <img src="docs/images/bandeja-claro.png" width="260" alt="Menú de la bandeja con el interruptor de la presencia y los perfiles">
</picture>
</div>

## Ligero

| | RPClient.exe | RPClient-standalone.exe |
|---|---|---|
| **Descarga** | Menos de 1 MB | Unos 59 MB, porque incluye .NET |
| **Necesita** | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) | Nada |
| **Memoria en la bandeja** | Unos 9 MB | Unos 9 MB |
| **Memoria con la ventana abierta** | Unos 40 MB | Unos 105 MB |

Son la misma aplicación y comparten tus perfiles y ajustes. La memoria es la que muestra el Administrador de tareas en Windows 11, con un perfil activo.

## Empezar

Necesitas Windows de 64 bits y la aplicación de escritorio de Discord abierta. RPClient se desarrolla y prueba en Windows 11; en Windows 10 no está probado.

1. Descarga **RPClient.exe** de la [última release](https://github.com/uriaFernando/RPClient/releases/latest) y guárdalo donde quieras tenerlo. Si Windows avisa, en inglés, de que falta .NET Desktop Runtime, elige **Download it now**, instálalo y vuelve a abrir RPClient. Si no puedes instalarlo, usa **RPClient-standalone.exe**, que ya lo incluye.
2. Crea una aplicación en el [Developer Portal de Discord](https://discord.com/developers/applications). Su nombre será el que se muestre por defecto.
3. Abre RPClient y pega el **Application ID** de tu aplicación.
4. Rellena la tarjeta y pulsa **Activar**.

El Application ID es público. RPClient nunca pide tu contraseña, un token ni el *Client Secret*.

> [!NOTE]
> El ejecutable no está firmado, así que Windows puede avisar la primera vez que lo abras. Para continuar, pulsa **Más información → Ejecutar de todas formas**.

**Para actualizar**, pulsa **Nueva versión** arriba en la ventana cuando aparezca, descarga el archivo, sal de RPClient desde la bandeja y sustituye el archivo por el nuevo. Tus perfiles se conservan. Si lo mueves de carpeta, vuelve a activar el inicio con Windows en Ajustes.

## Si algo no se ve

| Problema | Qué revisar |
|---|---|
| No aparece la actividad | En los ajustes de privacidad de Discord, activa la opción de compartir tu actividad. Comprueba también que no estás en invisible. |
| No ves tus botones | Es posible que Discord no te muestre los tuyos. Los demás sí los ven. |
| No se ve una imagen del portal | Debe llamarse igual que en **Rich Presence → Art Assets**. Las recién subidas pueden tardar unos minutos. |
| Una imagen por URL deja de verse | Los enlaces a adjuntos de Discord caducan. Usa otro alojamiento o súbela al portal. |
| No sale la canción | Comprueba que aparece en los controles multimedia de Windows (junto al volumen) y que el reproductor no está en **Ajustes → Programas que nunca se muestran**. |
| No reconoce el reproductor | En el navegador se reconoce por el título de la pestaña, así que ábrela una vez mientras suena. Si usas un panel lateral, elige la plataforma en **Ajustes → Música en el navegador**. |
| Salen vídeos, o series de Netflix y similares, como si fueran música | En **Ajustes → Música en el navegador → YouTube y otras páginas o vídeos**, elige «Solo si es una canción» o «No mostrar». |
| Con ese filtro deja de salir YouTube Music | No se ha reconocido su pestaña y la página no indica el álbum. Ábrela una vez mientras suena, o elige «Solo si es una canción». |
| El enlace lleva a una búsqueda | En Spotify se enlaza la canción exacta si se encuentra. En las demás plataformas se abre su buscador con la canción. |
| Al acabar la música sigue mi perfil | En **Automático**, elige «Nada» en **Si no se cumple ninguna**. |
| No sale la carátula | Discord solo admite imágenes públicas, así que se busca en Deezer. Si la canción no está allí, como pasa con muchos vídeos, se usa la imagen que hayas puesto. |
| Otra actividad sale por encima | Discord no permite elegir la prioridad. Pone primero «Compitiendo», después «Jugando» y al final «Escuchando» y «Viendo»; si coinciden, va antes la más reciente. Puedes cambiar el tipo en la primera línea de la tarjeta. |
| Una regla no actúa | La presencia tiene que estar activa. Si has elegido un perfil a mano, se mantiene hasta que cambie la regla que se cumple. |
| Los cambios tardan | Discord admite 5 cambios cada 20 segundos. RPClient espera y envía el último. |

## Privacidad

- Sin cuentas, telemetría ni anuncios.
- Tus perfiles y ajustes se guardan en `%APPDATA%\RPClient`, en archivos JSON.
- La música, el programa en uso, los programas abiertos y el uso del equipo se leen solo para enseñarlos en la ventana o cuando los usa el perfil o alguna regla. No se guardan, y solo salen de tu equipo si los pones en tu presencia.
- En **Ajustes → Programas que nunca se muestran** eliges cuáles no deben aparecer nunca como programa en uso ni como origen de la música.
- La presencia se envía a Discord por su conexión local, dentro de tu equipo.
- Por Internet solo consulta el nombre y las imágenes públicas de tu aplicación en Discord, y descarga las imágenes por URL que añadas para mostrarlas en la tarjeta.
- Si usas la carátula, envía a Deezer el título y el artista de la canción. Si suena en Spotify y usas su enlace, los envía también a ListenBrainz, con el álbum. Sin esas opciones no lo hace.
- Si eliges «Solo si es una canción» para los vídeos, envía a Deezer su título y su canal para averiguarlo. Viene desactivado.
- Una vez al día pregunta a GitHub el número de la última versión. No descarga nada, y puedes desactivarlo en **Ajustes**.
- Para saber en qué web suena la música, compara el título de la canción con los de las ventanas abiertas. No los guarda ni los envía.

Lo que pongas en tu presencia es visible para quien pueda ver tu perfil de Discord.

## Desarrollo

Con el [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) en Windows:

```powershell
git clone https://github.com/uriaFernando/RPClient.git
cd RPClient
dotnet run --project src/RPClient.App
```

- [CONTRIBUTING.md](CONTRIBUTING.md) (en inglés): cómo probar, traducir, proponer cambios y publicar versiones.
- [docs/arquitectura.md](docs/arquitectura.md): cómo está organizado el código y por qué.

## Licencia

[MIT](LICENSE). Inspirado en [Discord-CustomRP](https://github.com/maximmax42/Discord-CustomRP), sin compartir código con él.

RPClient es un proyecto independiente, sin relación con Discord Inc.
