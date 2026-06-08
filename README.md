# MockWebhookServer

Webhook **gönderen** sistemleri test etmek için kullanılan, kasıtlı olarak kötü davranabilen küçük bir HTTP sunucusu. 
.NET 8 minimal API ile yazılmıştır.

> Gerçek bir webhook alıcısı değildir — webhook **gönderen** tarafın retry, backoff ve idempotency davranışını sınamak için tasarlanmış bir "tuzak" / test ortamıdır.

## Ne işe yarar?

Bir sistemin başka bir yere webhook gönderdiği her senaryoda, gönderici tarafın aşağıdaki davranışlarını test etmek istersin:

- Karşı taraf **500** dönerse retry yapıyor mu?
- Karşı taraf bir süre **500**, sonra **200** dönerse pes etmeden devam ediyor mu?
- Retry'larda aynı `X-Webhook-Retry-Id` gönderiyor mu? (idempotency)
- Body, header'lar ve sıralama beklediğin gibi mi?

Bu sunucu, istenen davranışı (her zaman hata, her zaman başarı, N kez hata sonra başarı) tek bir endpoint üzerinden simüle eder ve gelen her isteği konsola loglar.

### Tipik kullanım alanları
- Kendi servislerinin webhook çıktısını test etmek
- 3rd party entegrasyonların (Stripe, GitHub, Shopify benzeri) sahte tarafını oluşturmak
- CI / staging ortamında webhook akışlarını doğrulamak
- Geliştirme sırasında retry/backoff mantığını gözle görmek

## Çalıştırma

```bash
dotnet run
```

Varsayılan olarak `http://localhost:5050` üzerinde dinler. Portu değiştirmek için `Program.cs`'in en altındaki `app.Run("http://localhost:5050")` satırını düzenle.

## Endpointler

Tüm endpointler `POST` (aksi belirtilmedikçe). Body ve header tamamen serbesttir — sunucu yalnızca loglar.

| Endpoint | Davranış |
|---|---|
| `POST /webhook/500` | Her zaman **500** döner. "Sürekli hata" senaryosu. |
| `POST /webhook/200` | Her zaman **200 OK** döner. "Sürekli başarı" senaryosu. |
| `POST /webhook/flaky` | Bir sayaç tutar; sayaç > 0 ise **500** döner ve sayacı azaltır, 0 olunca **200** dönmeye başlar. |
| `POST /webhook/flaky/set/{n}` | Flaky sayacını `n` yapar. Sonraki `n` çağrı 500 dönecek, ardından 200'e geçecek. |
| `POST /webhook/reset` | Flaky sayacını sıfırlar. Sonraki çağrı direkt 200 döner. |
| `GET  /webhook/state` | Anlık flaky sayaç değerini JSON olarak döner. |

### Örnek akışlar

**1. Sürekli 500 — :**
```bash
curl -X POST http://localhost:5050/webhook/500 \
     -H "X-Webhook-Retry-Id: abc-123" \
     -d '{"event":"order.created"}'
```

**2. Önce 3 kez 500, sonra 200 — flaky senaryo:**
```bash

curl -X POST http://localhost:5050/webhook/flaky/set/3


curl -X POST http://localhost:5050/webhook/flaky
# 500 (sayaç 2 -> 1)
curl -X POST http://localhost:5050/webhook/flaky
# 500 (sayaç 1 -> 0)
curl -X POST http://localhost:5050/webhook/flaky
# 200 ✅
curl -X POST http://localhost:5050/webhook/flaky
```

**3. Sayaç durumunu kontrol:**
```bash
curl http://localhost:5050/webhook/state
# {"flakyRemainingFailures":2}
```

**4. Temizle:**
```bash
curl -X POST http://localhost:5050/webhook/reset
```

## Konsol Logları

Gelen her istek için şunlar yazdırılır:
- Zaman damgası
- Hangi endpoint'e geldiği ve dönen status code
- `X-Webhook-Retry-Id` header'ı (idempotency takibi için)
- Body'nin ilk 200 karakteri

Örnek çıktı:
```
[14:32:10.421] POST /webhook/flaky    -> 500  X-Webhook-Retry-Id: abc-123
           body: {"event":"order.created","id":42}
[14:32:11.108] POST /webhook/flaky    -> 500  X-Webhook-Retry-Id: abc-123
           body: {"event":"order.created","id":42}
[14:32:12.553] POST /webhook/flaky    -> 200  X-Webhook-Retry-Id: abc-123
           body: {"event":"order.created","id":42}
```

Retry'larda `X-Webhook-Retry-Id`'nin aynı kalması, gönderen tarafın idempotency'yi doğru kurguladığını gösterir.


## Gereksinimler

- .NET 8 SDK
