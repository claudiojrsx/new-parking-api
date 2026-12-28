# Parking API — imagem de produção (usada pelo pacote parking-deploy
# e pelo Render no combo gratuito — ver parking-deploy/render.yaml).
# Build a partir da raiz do backend:  docker build -t parking-api .
# Em desenvolvimento nada muda: continua dotnet run no perfil http.
# Porta: a imagem escuta na 8080 (compose), mas se a variável PORT
# existir (Render injeta), o código escuta 0.0.0.0:$PORT por cima.

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restaura primeiro só com os .csproj para aproveitar o cache de camadas.
COPY global.json Parking.sln ./
COPY src/Parking.Api/Parking.Api.csproj src/Parking.Api/
COPY src/Parking.Application/Parking.Application.csproj src/Parking.Application/
COPY src/Parking.Domain/Parking.Domain.csproj src/Parking.Domain/
COPY src/Parking.Infrastructure/Parking.Infrastructure.csproj src/Parking.Infrastructure/
RUN dotnet restore src/Parking.Api/Parking.Api.csproj

COPY src/ src/
RUN dotnet publish src/Parking.Api/Parking.Api.csproj \
      -c Release --no-restore -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# curl é usado pelo healthcheck do docker-compose (GET /health).
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl \
 && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

# Fotos de capa: volume persistente é montado aqui pelo compose.
# A pasta precisa existir na imagem, já do usuário app, para o volume
# nascer com a permissão certa.
RUN mkdir -p /app/wwwroot/uploads/parking-lots \
 && chown -R app:app /app/wwwroot

# Usuário não-root que já vem na imagem oficial do ASP.NET Core.
USER app

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true

EXPOSE 8080
ENTRYPOINT ["dotnet", "Parking.Api.dll"]
