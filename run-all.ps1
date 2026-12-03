# Script khởi chạy toàn bộ hệ thống Đấu giá trực tuyến
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " HỆ THỐNG ĐẤU GIÁ TRỰC TUYẾN - MICROSERVICES RUNNER" -ForegroundColor Yellow
Write-Host "==========================================================" -ForegroundColor Cyan

$root = $PSScriptRoot

Write-Host "1. Khởi chạy Auction.BidValidation.Grpc (Port 50051 & 5220)..." -ForegroundColor Green
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root\src\Auction.BidValidation.Grpc'; dotnet run"

Start-Sleep -Seconds 2

Write-Host "2. Khởi chạy Auction.Hub (SignalR Hub Port 5002)..." -ForegroundColor Green
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root\src\Auction.Hub'; dotnet run"

Start-Sleep -Seconds 2

Write-Host "3. Khởi chạy Auction.AuditWorker (RabbitMQ Audit Consumer)..." -ForegroundColor Green
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root\src\Auction.AuditWorker'; dotnet run"

Start-Sleep -Seconds 2

Write-Host "4. Khởi chạy Auction.Api (REST API & Web UI Port 5000)..." -ForegroundColor Green
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root\src\Auction.Api'; dotnet run"

Write-Host "`nĐã kích hoạt toàn bộ 4 dịch vụ!" -ForegroundColor Cyan
Write-Host "- Web Dashboard: http://localhost:5000" -ForegroundColor Yellow
Write-Host "- API Scalar Docs: http://localhost:5000/scalar/v1" -ForegroundColor Yellow
Write-Host "- SignalR Hub: http://localhost:5002/hubs/auction" -ForegroundColor Yellow
Write-Host "- gRPC Service: http://localhost:50051" -ForegroundColor Yellow
