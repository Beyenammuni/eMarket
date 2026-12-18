# Pazora Fazla Stok Pilot Kontrol Listesi

Bu kontrol listesi, `feature/pazora-surplus-opportunities` prototipini gerçek bir mağazada güvenli biçimde değerlendirmek içindir. Ürün bir karar destek prototipidir; gıda güvenliği veya otomatik fiyatlama sistemi değildir.

## 1. Teknik doğrulama

- [ ] Backend testleri çalıştırıldı: `dotnet test eMarket.slnx --configuration Release`.
- [ ] Backend derlemesi başarılı: `dotnet build eMarket.slnx --configuration Release`.
- [ ] Frontend tür kontrolü ve derlemesi başarılı: `npm run build`.
- [ ] Seller hesabı geçerli bir aktif işletme bağlamına sahip.
- [ ] İşletme kullanıcısında `Permissions.Business.View` yetkisi var.
- [ ] `GET /api/seller/inventory/surplus-opportunities` yalnızca giriş yapan kullanıcının işletme verisini döndürüyor.
- [ ] Başka işletmeye ait veya pasif bir `branchId` isteği reddediliyor.
- [ ] Şube kapsamındaki stok, varyantların rezerve edilmemiş kullanılabilir miktarlarının toplamı.
- [ ] Stok veya satış verisi bulunmayan ürünler fazla stok olarak etiketlenmiyor.

## 2. Mağaza içi pilot akışı

1. Mağaza yöneticisi **Fazla Stok Fırsatları** ekranını açar.
2. Sistem ürünleri mevcut stok ve son 30 günlük tamamlanmış satış sinyallerine göre listeler.
3. Yönetici ürünün fiziksel stoğunu, şubesini, varyantını, parti/lot bilgisini ve son kullanma tarihini kendi kayıtlarından doğrular.
4. Yönetici saklama koşullarının uygun olduğunu ve ürünün satışa sunulabileceğini doğrular.
5. Uygunsa kampanya yönetiminde indirimi manuel oluşturur; uygun değilse ürüne işlem yapmaz.
6. Kampanya süresi sonunda satılan, kalan ve imha/iadeye giden miktarlar kaydedilir.

## 3. Ölçülecek göstergeler

Pilot öncesinde başlangıç dönemi belirlenmeli ve aynı mağaza/ürün grubu için karşılaştırma yapılmalıdır.

- İnceleme için işaretlenen ürün adedi.
- Yönetici tarafından doğrulanan fazla stok adedi.
- Yanlış pozitif oranı (önerildiği halde fazla stok olmadığı görülenler).
- Kampanya öncesi ve sonrası satış hızı.
- Son kullanma tarihinden önce satılan ek miktar.
- Kampanya sonrası elde kalan miktar.
- Gerçekleşen indirim tutarı ve mağazanın geri kazandığı gelir.
- Müşterinin ödediği tutardaki doğrulanabilir tasarruf.
- Gıda güvenliği olayı veya uygunsuz ürün satışı (hedef: sıfır).

Önlenen gıda atığı, yalnızca başlangıç senaryosuna göre gerçekten satılmayacak/imha edilecek miktarın doğrulanabildiği durumlarda raporlanmalıdır. Sadece indirimli satış yapmak, tek başına önlenen atık kanıtı değildir.

## 4. Mevcut prototipin sınırları

- Son kullanma tarihi, parti/lot, sıcaklık ve saklama verileri henüz sisteme kaydedilmiyor.
- Tahmin, son 30 günlük satış ortalamasına dayalı basit bir göstergedir; doğruluğu ölçülmemiştir.
- Tüketici tarafında yakındaki fazla ürünleri bulma veya hane bütçesiyle eşleştirme henüz uygulanmamıştır.
- Otomatik indirim, bağış, sipariş veya stok değişikliği yapılmaz.
- Ürün uygunluğu ve gıda güvenliği kararı mağaza yöneticisinin doğrulamasına bağlıdır.

## 5. Tüketici eşleştirmesine geçiş kapısı

Tüketiciye özel fazla ürün teklifleri açılmadan önce:
1. Parti/lot bazlı son kullanma tarihi ve stok miktarı izlenmeli.
2. Lot miktarları mevcut şube/ürün stoğuyla tutarlı tutulmalı.
3. Teklifin hangi şube ve hangi partiye ait olduğu açıkça belirtilmeli.
4. Mesafe/teslimat uygunluğu ve tüketici rızası kontrol edilmeli.
5. Satış anında stok ve son kullanma tarihi tekrar doğrulanmalı.
6. Pilot sonuçları güvenlik, tasarruf ve atık metrikleriyle değerlendirilmelidir.

Bu koşullar sağlanmadan Pazora için "son kullanma tarihine yaklaşan ürünleri otomatik tespit eder", "gıda israfını azaltır" veya belirli bir tasarruf yüzdesi sağlar şeklinde iddia kullanılmamalıdır.
