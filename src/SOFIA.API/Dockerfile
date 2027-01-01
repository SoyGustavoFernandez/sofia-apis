FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS base
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:1c547a334138af68cb39bc40ac7cb312d805818994691ac7bd4548340947a0fa AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["src/SOFIA.API/SOFIA.API.csproj", "src/SOFIA.API/"]
COPY ["src/SOFIA.Application/SOFIA.Application.csproj", "src/SOFIA.Application/"]
COPY ["src/SOFIA.Domain/SOFIA.Domain.csproj", "src/SOFIA.Domain/"]
COPY ["src/SOFIA.Infrastructure/SOFIA.Infrastructure.csproj", "src/SOFIA.Infrastructure/"]
COPY ["src/SOFIA.SharedKernel/SOFIA.SharedKernel.csproj", "src/SOFIA.SharedKernel/"]

RUN dotnet restore "src/SOFIA.API/SOFIA.API.csproj"

COPY . .
WORKDIR "/src/src/SOFIA.API"
RUN dotnet build "SOFIA.API.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "SOFIA.API.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

# Directorio para logs rotativos de Serilog
RUN mkdir -p /app/logs && chown $APP_UID /app/logs

USER $APP_UID

ENTRYPOINT ["dotnet", "SOFIA.API.dll"]
