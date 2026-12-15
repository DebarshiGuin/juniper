FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compile
WORKDIR /src
COPY Juniper.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /out --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=compile /out .
RUN mkdir -p App_Data && chown app:app App_Data
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet","Juniper.dll"]
