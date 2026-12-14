FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Mango.Web/Mango.Web.csproj Mango.Web/
RUN dotnet restore Mango.Web/Mango.Web.csproj

COPY Mango.Web/ Mango.Web/
RUN dotnet publish Mango.Web/Mango.Web.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_GCHeapHardLimit=0x16000000
EXPOSE 8080
USER app

ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet Mango.Web.dll"]
