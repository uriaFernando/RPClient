# Contribuir a RPClient

## Preparar el entorno

Necesitas Windows y el [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). No hacen falta más herramientas.

| Para | Comando |
|---|---|
| Abrir la aplicación | `dotnet run --project src/RPClient.App` |
| Pasar las pruebas | `dotnet test` |
| Crear el ejecutable | `dotnet publish src/RPClient.App -c Release -r win-x64 --self-contained -o publish` |

Las pruebas usan un Discord simulado, así que no cambian tu presencia. La aplicación sí: usa tu Discord y los datos de `%APPDATA%\RPClient`. Si ya tienes una copia abierta, `dotnet run` solo muestra esa; ciérrala antes desde la bandeja.

## Proponer un cambio

1. Crea una rama desde `main`.
2. Haz el cambio y añade pruebas si modifica el comportamiento.
3. Abre un pull request. GitHub pasará las pruebas, compilará el ejecutable y comprobará que arranca. Puedes descargarlo desde la propia ejecución.

Las advertencias del compilador cuentan como errores. Los textos de la interfaz, los comentarios y los commits van en español; los nombres del código, en inglés.

## Publicar una versión

Cada push o merge a `main` publica una [release](https://github.com/uriaFernando/RPClient/releases) con `RPClient.exe`, siempre que pasen las pruebas y el ejecutable arranque.

- **Número:** `2.0.N`, donde `N` aumenta solo. Para pasar a `2.1` o `3.0`, cambia la versión en [release.yml](.github/workflows/release.yml).
- **Notas:** son los títulos de los commits desde la versión anterior, así que conviene que se entiendan por sí solos.
- **Sin publicar:** añade `[skip ci]` al mensaje del commit, por ejemplo si solo cambias documentación. Tampoco se pasarán las pruebas.
