# Beast Vault API

[English](README.md) · [Español](README.es.md) · [Cliente web](https://github.com/David-H-Afonso/BeastVault.Front) · [Actions](https://github.com/David-H-Afonso/BeastVault.Api/actions) · [Versiones](https://github.com/David-H-Afonso/BeastVault.Api/releases)

Beast Vault es un gestor local para importar, consultar y organizar tus archivos
Pokémon `.pk*` obtenidos legítimamente. La API ofrece búsquedas, etiquetas,
comparación y exportación a Showdown con ASP.NET Core, EF Core y SQLite.
Consulta la [licencia y condiciones de uso](LICENSE.md). El proyecto es independiente
y no está afiliado a Nintendo ni a The Pokémon Company.

## Ejecutar en local

Instala el [SDK de .NET 9](https://dotnet.microsoft.com/download/dotnet/9.0).
Define una clave aleatoria y única en `JWT_SECRET_KEY`. Configura
`BEASTVAULT_DB_PATH` y `BEASTVAULT_POKEMON_PATH` con rutas de escritura para la
base y los archivos originales. `CORS_ALLOWED_ORIGINS` admite los orígenes
exactos del navegador en producción. No guardes estas credenciales en Git.

```sh
git clone https://github.com/David-H-Afonso/BeastVault.Api.git
cd BeastVault.Api
dotnet restore BeastVault.Api.sln
dotnet run --project BeastVault.Api.csproj --launch-profile http
```

El perfil HTTP escucha en **http://localhost:5111**. Abre `/swagger` para
consultar el contrato y `/health` para comprobar el estado. SQLite se migra
al arrancar. Para usar HTTPS, prepara el certificado con `dotnet dev-certs https --trust`
y usa `--launch-profile https` (**https://localhost:7178**).

## Household

Registra la URI de retorno exacta de `beast-vault` en `HOUSEHOLD_REDIRECT_URIS`.
La conexión solicita el consentimiento del usuario y cada lectura, descarga o
edición usa un permiso explícito y la cuenta autorizada. Consulta el
[contrato de renovación y revocación](docs/household-integration.md).

## Compilar, probar y publicar

```sh
dotnet build BeastVault.Api.sln --configuration Release
dotnet test BeastVault.Api.sln --configuration Release --no-build
node scripts/versioning/cli.mjs install
```

Node.js 22+ solo es necesario para los [hooks de versionado por commit](scripts/versioning/README.md).
Actions comprueba versiones, build y pruebas. En `main` publica el HEAD verificado
como `ghcr.io/david-h-afonso/beastvault-api:<versión>` y crea la release de GitHub;
`ci/*` solo construye la imagen.

El contenedor escucha en el puerto **8080**. Conserva los volúmenes
`/app/data`, `/app/pokemon` y `/app/assets` y haz una copia de la base y los
archivos Pokémon antes de actualizar la imagen en tu Compose. Si la API no
arranca, revisa `/health`, la clave de firma y los permisos del volumen. Para
errores de integración, verifica la URI exacta. Comunica problemas reproducibles
en [GitHub Issues](https://github.com/David-H-Afonso/BeastVault.Api/issues).
