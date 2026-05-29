FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY ["src/CleanArcStack.API/CleanArcStack.API.csproj", "src/CleanArcStack.API/"]
COPY ["src/CleanArcStack.Application/CleanArcStack.Application.csproj", "src/CleanArcStack.Application/"]
COPY ["src/CleanArcStack.Domain/CleanArcStack.Domain.csproj", "src/CleanArcStack.Domain/"]
COPY ["src/CleanArcStack.Infrastructure/CleanArcStack.Infrastructure.csproj", "src/CleanArcStack.Infrastructure/"]

RUN dotnet restore "src/CleanArcStack.API/CleanArcStack.API.csproj"

COPY . .

RUN dotnet publish "src/CleanArcStack.API/CleanArcStack.API.csproj" \
    -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

EXPOSE 8080

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "CleanArcStack.API.dll"]

