FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /src

COPY ["src/SOFIA.DbUp/SOFIA.DbUp.csproj", "src/SOFIA.DbUp/"]
RUN dotnet restore "src/SOFIA.DbUp/SOFIA.DbUp.csproj"

COPY . .
WORKDIR "/src/src/SOFIA.DbUp"
RUN dotnet publish "SOFIA.DbUp.csproj" -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:10.0@sha256:21d7f7b3d42da24365f872cf2f1ecf2eb7fa06dbe64f4734f8caccf227d9be5a AS final
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "SOFIA.DbUp.dll"]
