FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Mango.Service.ProductApi/Mango.Service.ProductApi.csproj Mango.Service.ProductApi/
RUN dotnet restore Mango.Service.ProductApi/Mango.Service.ProductApi.csproj

COPY Mango.Service.ProductApi/ Mango.Service.ProductApi/
RUN dotnet publish Mango.Service.ProductApi/Mango.Service.ProductApi.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_GCHeapHardLimit=0x16000000
EXPOSE 8080
USER app

ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet Mango.Service.ProductApi.dll"]
