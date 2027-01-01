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

# Tạo non-root user cố định (không cho shell login) và cấp quyền các thư mục ghi runtime
RUN groupadd --system appgroup \
    && useradd --system --gid appgroup --create-home --shell /usr/sbin/nologin appuser \
    && mkdir -p /app/wwwroot/uploads \
    && chown -R appuser:appgroup /app /app/wwwroot/uploads

COPY --from=build --chown=appuser:appgroup /app/publish .

# Lắng nghe cổng PORT do Render (hoặc cloud host) cấp, mặc định 8080 (> 1024 cho non-root)
ENV PORT=8080
EXPOSE 8080

USER appuser

ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet FoodDelivery.dll"]
