FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Mango.GateAwaySolution/Mango.GateAwaySolution.csproj Mango.GateAwaySolution/
RUN dotnet restore Mango.GateAwaySolution/Mango.GateAwaySolution.csproj

COPY Mango.GateAwaySolution/ Mango.GateAwaySolution/
RUN dotnet publish Mango.GateAwaySolution/Mango.GateAwaySolution.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_GCHeapHardLimit=0x16000000
EXPOSE 8080
USER app

ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet Mango.GateAwaySolution.dll"]

