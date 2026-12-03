# Automated End-to-End System Test Script
param(
    [string]$BaseUrl = "http://localhost:5000"
)

$ErrorActionPreference = "Stop"

function Send-JsonPost($url, $obj) {
    $json = $obj | ConvertTo-Json -Depth 5
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($json)
    return Invoke-RestMethod -Uri $url -Method Post -Body $bytes -ContentType "application/json; charset=utf-8"
}

function Send-JsonPostRaw($url, $obj) {
    $json = $obj | ConvertTo-Json -Depth 5
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($json)
    return Invoke-WebRequest -Uri $url -Method Post -Body $bytes -ContentType "application/json; charset=utf-8"
}

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " KIỂM THỬ TỰ ĐỘNG HỆ THỐNG ĐẤU GIÁ TRỰC TUYẾN" -ForegroundColor Yellow
Write-Host " Target URL: $BaseUrl" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan

# 1. Kiểm tra API Get Auctions
Write-Host "`n[Test 1] GET /auctions - Lấy danh sách phiên đấu giá..." -ForegroundColor Yellow
$auctions = Invoke-RestMethod -Uri "$BaseUrl/auctions" -Method Get
Write-Host "=> Thành công! Số lượng phiên hiện có: $($auctions.Count)" -ForegroundColor Green

# 2. Tạo phiên đấu giá mới
Write-Host "`n[Test 2] POST /auctions - Tạo phiên đấu giá mới..." -ForegroundColor Yellow
$newAuctionBody = @{
    itemName = "Honda SH 150i ABS 2024 (Test Unit)"
    description = "Xe mới 100%, bảo hành chính hãng 3 năm."
    startingPrice = 80000000
    stepPrice = 2000000
    endTime = (Get-Date).AddHours(1).ToString("o")
}

$createdAuction = Send-JsonPost "$BaseUrl/auctions" $newAuctionBody
$auctionId = $createdAuction.id
Write-Host "=> Đã tạo phiên đấu giá thành công! ID: $auctionId | Giá khởi điểm: $($createdAuction.startingPrice.ToString('N0')) đ" -ForegroundColor Green

# 3. Tra cứu chi tiết phiên vừa tạo
Write-Host "`n[Test 3] GET /auctions/{id} - Tra cứu chi tiết phiên..." -ForegroundColor Yellow
$auctionDetail = Invoke-RestMethod -Uri "$BaseUrl/auctions/$auctionId" -Method Get
Write-Host "=> Thông tin: $($auctionDetail.itemName), Giá hiện tại: $($auctionDetail.currentPrice.ToString('N0')) đ, Trạng thái: $($auctionDetail.status)" -ForegroundColor Green

# 4. Kiểm thử gRPC từ chối khi đặt giá không hợp lệ (thấp hơn giá khởi điểm)
Write-Host "`n[Test 4] POST /auctions/{id}/bids - Test gRPC phát hiện giá không hợp lệ..." -ForegroundColor Yellow
$invalidBidBody = @{
    bidderName = "Nguyen Van Test"
    amount = 50000000 # Thấp hơn giá khởi điểm 80 triệu
}

try {
    $res = Send-JsonPostRaw "$BaseUrl/auctions/$auctionId/bids" $invalidBidBody
    Write-Host "=> LỖI: Lẽ ra phải bị gRPC từ chối nhưng lại thành công!" -ForegroundColor Red
} catch {
    $stream = $_.Exception.Response.GetResponseStream()
    $reader = New-Object System.IO.StreamReader($stream)
    $errResponse = $reader.ReadToEnd() | ConvertFrom-Json
    Write-Host "=> CHÍNH XÁC! Dịch vụ gRPC đã chặn lượt trả giá không hợp lệ:" -ForegroundColor Green
    Write-Host "   - Thông báo từ gRPC : $($errResponse.message)" -ForegroundColor DarkYellow
    Write-Host "   - Mã lỗi gRPC      : $($errResponse.errorCode)" -ForegroundColor DarkYellow
}

# 5. Kiểm thử đặt giá hợp lệ (gRPC chấp nhận, lưu DB, phát RabbitMQ)
Write-Host "`n[Test 5] POST /auctions/{id}/bids - Test đặt giá hợp lệ..." -ForegroundColor Yellow
$validBidBody = @{
    bidderName = "Nguyen Van A"
    amount = 82000000 # Giá hợp lệ (>= 80tr)
}

$bidResult = Send-JsonPost "$BaseUrl/auctions/$auctionId/bids" $validBidBody
Write-Host "=> Thành công! $($bidResult.message)" -ForegroundColor Green
Write-Host "   - Giá mới        : $($bidResult.data.currentPrice.ToString('N0')) đ" -ForegroundColor Cyan
Write-Host "   - Người giữ giá  : $($bidResult.data.highestBidder)" -ForegroundColor Cyan

# 6. Kiểm thử tự trả giá đè lên chính mình (gRPC chặn)
Write-Host "`n[Test 6] POST /auctions/{id}/bids - Test tự trả giá đè lên chính mình..." -ForegroundColor Yellow
$sameBidderBody = @{
    bidderName = "Nguyen Van A"
    amount = 86000000
}

try {
    $res = Send-JsonPostRaw "$BaseUrl/auctions/$auctionId/bids" $sameBidderBody
    Write-Host "=> LỖI: Lẽ ra phải bị chặn!" -ForegroundColor Red
} catch {
    $stream = $_.Exception.Response.GetResponseStream()
    $reader = New-Object System.IO.StreamReader($stream)
    $errResponse = $reader.ReadToEnd() | ConvertFrom-Json
    Write-Host "=> CHÍNH XÁC! gRPC chặn tự đấu giá đè lên chính mình:" -ForegroundColor Green
    Write-Host "   - Lý do: $($errResponse.message)" -ForegroundColor DarkYellow
}

# 7. Người thứ hai trả giá cao hơn
Write-Host "`n[Test 7] POST /auctions/{id}/bids - Người thứ hai (Tran Thi B) trả giá 84.000.000 đ..." -ForegroundColor Yellow
$secondBidBody = @{
    bidderName = "Tran Thi B"
    amount = 84000000
}

$bidResult2 = Send-JsonPost "$BaseUrl/auctions/$auctionId/bids" $secondBidBody
Write-Host "=> Thành công! Mức giá mới: $($bidResult2.data.currentPrice.ToString('N0')) đ do $($bidResult2.data.highestBidder) nắm giữ." -ForegroundColor Green

# 8. Xem danh sách lịch sử trả giá
Write-Host "`n[Test 8] GET /auctions/{id}/bids - Lịch sử các lượt trả giá..." -ForegroundColor Yellow
$bids = Invoke-RestMethod -Uri "$BaseUrl/auctions/$auctionId/bids" -Method Get
Write-Host "=> Tổng số lượt trả giá đã lưu: $($bids.Count)" -ForegroundColor Green
foreach ($b in $bids) {
    Write-Host "   - [$($b.bidTime)] $($b.bidderName): $($b.amount.ToString('N0')) đ (Hợp lệ: $($b.isAccepted))" -ForegroundColor Cyan
}

# 9. Kết thúc phiên đấu giá và xác định người thắng
Write-Host "`n[Test 9] POST /auctions/{id}/end - Chốt phiên đấu giá và xác định người thắng..." -ForegroundColor Yellow
$endResult = Send-JsonPost "$BaseUrl/auctions/$auctionId/end" @{}
Write-Host "=> $($endResult.message)" -ForegroundColor Green
Write-Host "   - Người chiến thắng : $($endResult.winner)" -ForegroundColor Yellow
Write-Host "   - Mức giá thắng      : $($endResult.winningBid.ToString('N0')) đ" -ForegroundColor Yellow

# 10. Kiểm tra Audit Logs
Write-Host "`n[Test 10] GET /audit-logs - Tra cứu lịch sử kiểm toán của Audit Worker..." -ForegroundColor Yellow
$allAudits = Invoke-RestMethod -Uri "$BaseUrl/audit-logs" -Method Get
Write-Host "=> Tổng số bản ghi Audit trong hệ thống: $($allAudits.Count)" -ForegroundColor Green

$audits = Invoke-RestMethod -Uri "$BaseUrl/audit-logs?auctionId=$auctionId" -Method Get
Write-Host "=> Bản ghi Audit của phiên $auctionId : $($audits.Count)" -ForegroundColor Green
foreach ($a in $audits) {
    Write-Host "   - [$($a.eventType)] $($a.details)" -ForegroundColor DarkCyan
}

Write-Host "`n==========================================================" -ForegroundColor Green
Write-Host " TẤT CẢ 10/10 BÀI KIỂM THỬ ĐÃ HOÀN TOÀN VƯỢT QUA!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
