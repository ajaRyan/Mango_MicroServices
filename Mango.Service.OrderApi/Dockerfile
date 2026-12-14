FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Mango.Service.OrderApi/Mango.Service.OrderApi.csproj Mango.Service.OrderApi/
RUN dotnet restore Mango.Service.OrderApi/Mango.Service.OrderApi.csproj

COPY Mango.Service.OrderApi/ Mango.Service.OrderApi/
RUN dotnet publish Mango.Service.OrderApi/Mango.Service.OrderApi.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_GCHeapHardLimit=0x16000000
EXPOSE 8080
USER app

ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet Mango.Service.OrderApi.dll"]
