# Pazora Adaptive Basket Intelligence — BİGG Teknik Ürün Planı

## 1. Ürün tanımı

Pazora Adaptive Basket Intelligence, farklı satıcılardaki ürünleri tek bir satın alma kararında değerlendiren; bütçe, ürün bulunabilirliği, kategori kapsamı, satıcı sayısı ve kullanıcının açıkça belirttiği tercihleri birlikte ele almayı hedefleyen açıklanabilir bir sepet karar motorudur.

Ürün, genel amaçlı bir sohbet botu değildir. Temel çıktısı, gerçek katalog kayıtlarından oluşturulmuş, fiyat ve stok sınırlarını aşmayan, ürün bazında miktar ve seçim gerekçesi sunan uygulanabilir sepet planlarıdır.

## 2. Çözülen problem

Çok satıcılı pazaryerlerinde kullanıcı:
- Aynı ihtiyacı karşılayan ürünleri farklı satıcılar arasında karşılaştırmak zorunda kalır.
- Toplam sepet bütçesini, tekil ürün fiyatlarından ayrı olarak takip eder.
- Stokta olmayan veya bütçeyi aşan ürünler için alternatifleri manuel arar.
- Fiyat, çeşitlilik, satıcı sayısı ve kişisel gereksinimler arasında ödünleşimleri kolayca göremez.

Pazora'nın hedefi bu karar yükünü azaltmak ve kullanıcıya tek bir öneri yerine karşılaştırılabilir alternatifler sunmaktır.

## 3. Mevcut prototip

İlk prototipte:
- Aktif ve stokta bulunan katalog ürünleri aranır.
- Para birimi filtrelenir; farklı para birimleri birbirleriyle karşılaştırılmaz.
- Kullanıcı bütçesi, stok ve isteğe bağlı kategori/satıcı/ürün hariç tutma filtreleri uygulanır.
- Üç açıklanabilir strateji sunulur: düşük birim maliyet, kategori çeşitliliği ve daha az satıcıya yönelim.
- Her planda ürün, miktar, satır toplamı, toplam tutar, kalan bütçe ve satıcı sayısı gösterilir.
- Mevcut sepet API'si seçilen planı tekrar sunucu doğrulamasına tabi tutarak sepete ekler.

Mevcut stratejiler deterministik sezgisel yöntemlerdir. Küresel optimum buldukları veya tek başlarına bilimsel yenilik oluşturdukları iddia edilmez. Aday katalog kapsamı prototipte en fazla 100 ürünle sınırlıdır.

## 4. Ar-Ge yönü ve teknik geliştirme

Bir sonraki sürümde problem, karma tamsayılı optimizasyon modeli olarak ele alınacaktır.

Karar değişkenleri:
- x_i: i ürününden satın alınacak tam sayı paket/adet miktarı.
- y_j: j satıcısının sepette kullanılıp kullanılmadığını belirten ikili değişken.

Sert kısıtlar:
- Toplam maliyet kullanıcının bütçesini aşamaz.
- Ürün miktarı doğrulanmış mevcut stoktan fazla olamaz.
- Ürün aktif, satılabilir ve seçilen para biriminde olmalıdır.
- Açıkça hariç tutulan ürünler seçilemez.
- Kişisel sağlık/gıda kısıtları yalnızca gerekli açık rıza mevcutsa ve güvenilir veri yeterliyse uygulanır; bilinmeyen alerjen veya besin bilgisi güvenli kabul edilmez.

Optimizasyon hedefleri aşamalı/öncelikli biçimde ele alınacaktır:
1. Güvenlik ve zorunlu kısıt ihlallerini sıfırlamak.
2. Kullanıcının belirttiği ihtiyaç ve kategori kapsamını karşılamak.
3. Bütçe içinde toplam değeri iyileştirmek.
4. Tercih edilen ürünleri ve satıcıları mümkün olduğunca korumak.
5. Satıcı sayısı, kalan bütçe ve alternatif ürün değişimini azaltmak.

Bu modelin uygulanabilirliği, veri kalitesi ve hesaplama süresi deneylerle doğrulanmadan optimumluk iddiası kullanılmayacaktır.

## 5. Doğrulama ve deney tasarımı

Gerçek kataloglardan anonimleştirilmiş veya sentetik test senaryoları oluşturulacaktır. Her senaryoda aynı bütçe, ürün havuzu ve stok koşulları karşılaştırılacaktır.

Karşılaştırma taban çizgileri:
- En ucuz ürünleri sırayla seçen basit yaklaşım.
- Kullanıcının manuel sepeti.
- Pazora'nın sezgisel üç stratejisi.
- Geliştirilecek kısıt tabanlı optimizasyon motoru.

Ölçülecek metrikler:
- Bütçe ihlali sayısı (hedef: 0).
- Stok ihlali sayısı (hedef: 0).
- Zorunlu kısıt ihlali sayısı (hedef: 0).
- Aynı ihtiyaç kapsamındaki taban çizgiye göre sepet maliyeti.
- Karşılanan kategori/ihtiyaç oranı.
- Kullanılan farklı satıcı sayısı.
- Plan üretme süresi ve ürün sayısına göre ölçeklenme.
- Alternatif ürün önerilerinin kabul edilme oranı.

Her deney; veri kümesi sürümü, parametreler, algoritma sürümü ve sonuçlarla kaydedilecektir. Başarı yüzdeleri yalnızca deneyler tamamlandıktan sonra raporlanacaktır.

## 6. İş paketleri

1. **WP1 — Veri ve kısıt modeli:** Ürün, paket, fiyat, stok, kategori ve satıcı verilerinin tutarlılığını doğrulamak.
2. **WP2 — Optimizasyon motoru:** Çok amaçlı ve kısıt tabanlı çözümü uygulamak; sezgisel sürümle karşılaştırmak.
3. **WP3 — Güvenilir kişiselleştirme:** Açık rıza, doğrulanmış besin profilleri ve alerjen belirsizliğini güvenli biçimde ele almak.
4. **WP4 — Dinamik yeniden planlama:** Fiyat/stok değiştiğinde yalnızca etkilenen sepet kalemlerini yeniden değerlendirmek.
5. **WP5 — Pilot doğrulama:** Gerçek kullanıcı ve satıcılarla kullanılabilirlik, tasarruf, kabul oranı ve performans ölçmek.

## 7. Ticari değer

- **Tüketici:** Bütçeye uygun ve açıklanabilir satın alma alternatifleri.
- **Satıcı:** Ürün görünürlüğü, stok hareketi ve alternatif ürünlere yönlendirme.
- **Pazaryeri:** Sepet tamamlama, tekrar kullanım ve çok satıcılı alışveriş deneyiminin iyileştirilmesi.

Gelir modeli; pazaryeri komisyonu, satıcı abonelikleri ve gelişmiş ticari analiz hizmetleriyle uyumludur. Kullanıcıya sunulan sıralamanın ücretli satıcı etkisiyle gizlice değiştirilmemesi ürün güveni açısından temel ilkedir.

## 8. Riskler ve azaltımlar

- Eksik/yanlış stok: sepete ekleme ve ödeme sırasında sunucu tarafında yeniden doğrulama.
- Fiyat ve para birimi farkları: yalnızca aynı para birimini karşılaştırma; açık kur verisi ve zaman damgası olmadan dönüşüm yapmama.
- Eksik besin/alerjen verisi: tahmin üretmeme; belirsizliği kullanıcıya gösterme.
- Çok büyük katalog: aday havuzu, ön filtreleme ve hesaplama süresi limitleri.
- Kişisel sağlık verisi: açık rıza, veri minimizasyonu ve sağlık verisini genel alışverişten ayrı tutma.

## 9. BİGG başvurusu için doğru iddia

Pazora, çok satıcılı ticarette bütçe ve bulunabilirlik temelli sepet kararlarını açıklanabilir biçimde iyileştirmeyi hedefleyen bir yazılım/Ar-Ge ürünüdür. Yenilik iddiası, yalnızca yapay zekâ kullanılması veya alışveriş sepeti oluşturulması değildir; doğrulanabilir kısıtlar, ölçülebilir karar kalitesi ve dinamik yeniden planlama kabiliyetinin birlikte geliştirilmesi ve deneysel olarak gösterilmesidir.

Bu dokümandaki hedefler plan niteliğindedir; doğrulanmış deney sonucu, patent yeniliği veya kabul garantisi olarak yorumlanmamalıdır.
