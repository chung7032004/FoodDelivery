# Stage 1: Build ứng dụng
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy file .csproj và restore
COPY ["FoodDelivery.csproj", "./"]
RUN dotnet restore "FoodDelivery.csproj"

# Copy toàn bộ code và publish
COPY . .
RUN dotnet publish "FoodDelivery.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p /app/wwwroot/uploads

# Lắng nghe cổng PORT do Render (hoặc cloud host) cấp, mặc định 8080
ENV PORT=8080
EXPOSE 8080

ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet FoodDelivery.dll"]
