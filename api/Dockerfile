# Multi-stage build: compile with the SDK, ship the trim runtime.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY global.json .
COPY GdCoach.Api.csproj .
RUN dotnet restore GdCoach.Api.csproj

COPY . .
RUN dotnet publish GdCoach.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5189
EXPOSE 5189
ENTRYPOINT ["dotnet", "GdCoach.Api.dll"]
