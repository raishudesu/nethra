FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app
COPY Directory.Build.props .
COPY src/Nethra.Api/Nethra.Api.csproj src/Nethra.Api/
COPY src/Nethra.Domain/Nethra.Domain.csproj src/Nethra.Domain/
COPY src/Nethra.Infrastructure/Nethra.Infrastructure.csproj src/Nethra.Infrastructure/
RUN dotnet restore src/Nethra.Api/Nethra.Api.csproj
COPY src src
RUN dotnet publish src/Nethra.Api/Nethra.Api.csproj -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish .
# A named volume mounted here takes over this owner, so the non-root user can write to it.
RUN install -d -o $APP_UID -g $APP_UID -m 700 /keys
ENV Nethra__DataProtectionPath=/keys
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Nethra.Api.dll"]
