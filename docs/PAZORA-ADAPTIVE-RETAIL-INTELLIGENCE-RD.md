# Pazora Adaptive Retail Intelligence — Ar-Ge Tasarımı ve Doğrulama Planı

> Bu belge bir Ar-Ge hipotezini ve deney planını tanımlar. Patent yeniliği, küresel optimum veya ölçülmüş ticari etki iddiası değildir.

## 1. Ürün tezi

Pazora'nın hedefi yalnızca ürün önermek veya en ucuz sepeti üretmek değildir. Hedef, çok satıcılı perakendede değişen koşullara göre satın alma kararını yeniden kuran, kısıt ihlallerini engelleyen ve her değişikliğin nedenini açıklayan bir kapalı döngü karar destek sistemi geliştirmektir.

Sistem üç katmanda ele alınır:

1. Consumer decision intelligence: bütçe, ihtiyaç kapsamı, ürün tercihleri, mağaza sayısı ve (yalnızca açık rıza + doğrulanmış veri ile) beslenme/alerjen koşulları.
2. Retailer intelligence: stok riski, talep sinyalleri, ikame ürünler ve ürün görünürlüğü için karar desteği.
3. Adaptive coordination: fiyat/stok değişiminden etkilenen sepet kalemlerini belirleme, uygulanabilir alternatifleri hesaplama ve kullanıcıya onaylatma.

## 2. Yenilik hipotezi — neyin araştırılması gerekiyor?

Pazarda sepet oluşturma, fiyat karşılaştırma, ürün önerisi ve stok tahmini gibi tekil yetenekler zaten bulunur. Bu nedenle bunların herhangi birini tek başına özgün buluş olarak sunmuyoruz.

Araştırılacak hipotez şudur:

**Birden fazla satıcıdan gelen ürün ve stok verileri üzerinde; sert güvenlik/uygunluk kısıtlarını önceleyen, kullanıcı hedefleri arasındaki ödünleşimleri Pareto yaklaşımıyla görünür kılan ve katalog değişikliklerinde yalnızca etkilenen kararları yeniden optimize eden bir sistem, statik en-ucuz-sepet ve mevcut sezgisel yöntemlere kıyasla daha iyi ihtiyaç kapsamı ve karar kararlılığı sağlayabilir.**

Hipotez deneylerle yanlışlanabilir olmalıdır. Sonuçlar desteklemezse yenilik iddiası daraltılacaktır.

## 3. Mevcut prototip ve sınırları

Mevcut backend:
- Gerçek katalog araması üzerinden stokta bulunan ve seçilen para birimindeki ürünleri alır.
- Bütçe, kategori, tercih edilen satıcı ve hariç tutulan ürün filtrelerini uygular.
- Üç deterministik sezgisel plan üretir: düşük maliyet, kategori çeşitliliği ve daha az satıcı.
- Plan başına miktar, satır toplamı, genel toplam, kalan bütçe ve gerekçe döndürür.
- Sepete ekleme/ödeme sırasında fiyat ve stok yeniden doğrulamasını mevcut akışa bırakır.

Mevcut prototip global optimum bulmaz; ürün arama havuzu en fazla 100 adaydır. Arama servisi şu an ürünün genel stok miktarını kullanır; şube bazlı kullanılabilir stok ve rezervasyonları optimize etmez. Nutrition/allergen verisi bu endpoint'in aday modeline henüz dahil değildir. Bu nedenle sağlık güvenliği veya dinamik yeniden planlama özelliği varmış gibi sunulmayacaktır.

Bu aşamada sezgisel taban çizgisi için deterministik sıralama ve tekrar üretilebilirlik testleri eklenmektedir.

## 3.1 Ön patent/literatür taraması — kritik sınır

İlk açık kaynak taraması, genel fikir düzeyindeki yenilik iddiasını önemli ölçüde daraltmaktadır:

- [EP3901887A1 — Method for optimizing a shopping cart](https://patents.google.com/patent/EP3901887A1/en): çoklu satıcı sepetini maliyet, stok, teslimat/handling ve satıcı kısıtlarıyla optimize etme; mixed-integer programming örneği.
- [US20250209518A1 — Multi-Store Price Optimization and Seamless Checkout](https://patents.google.com/patent/US20250209518A1/en): çok mağazalı fiyat optimizasyonu, mağaza tercihleri, diyet kısıtları, bütçe, stok güncellemeleri ve birleşik sepet.
- [US20260065353A1 — Executing Automated Shopping Tasks](https://patents.google.com/patent/US20260065353A1/en): bütçe ve diyet tercihleri, çoklu alışveriş noktaları, stok/fiyat değişikliklerinde dinamik güncelleme, ikameler ve kullanıcıya açıklama.
- [WO2026143148A1 — AI-driven integrated grocery optimization](https://patents.google.com/patent/WO2026143148A1/en): çoklu perakendeci verisi, normalize edilmiş ürün havuzu, fiyat/kalite/tercih skoru, beslenme analizi, yemek planlama ve çoklu satıcı satın alma.
- [US9092811B2 — Guideline-based food purchase management](https://patents.google.com/patent/US9092811B2/en): kişiselleştirilmiş beslenme kılavuzu ve sağlık tercihlerinden alışveriş listesi üretme; dinamik yeniden planlama da açıklanmıştır.
- Tan & Karabatı (2013), [Retail inventory management with stock-out based dynamic demand substitution](https://doi.org/10.1016/j.ijpe.2012.10.002): stok tükenmesi sonrası dinamik ikameyi ve stok optimizasyonunu inceler.

Bu kaynaklar patentlerin geçerli, yürürlükte veya Pazora'yı ihlal ettiği anlamına gelmez; yalnızca istem ve açıklama kapsamlarının uzman tarafından incelenmesi gereken yakın teknik alanlar bulunduğunu gösterir. Bu tarama hukuki patentlenebilirlik veya freedom-to-operate görüşü değildir.

**Sonuç:** "çok satıcılı sepet + bütçe + diyet/alerjen + gerçek zamanlı stok/fiyat + AI önerisi" birleşimini tek başına yenilik olarak sunmak savunulamaz. Bu özelliklerin çoğu önceki patent ve yayınlarda zaten açıklanmıştır.

Pazora'nın araştırma odağı bu nedenle daha dar ve ölçülebilir olmalıdır:
1. Her önerinin kaynak/veri sürümü, doğrulama durumu ve belirsizliğini taşıyan bir karar kanıtı (decision provenance).
2. Bilinmeyen veya güncelliği geçmiş stok/alerjen/besin verisini güvenli biçimde "uygun değil / doğrulama gerekli" durumuna ayıran güvenilirlik modeli.
3. Yeni fiyat/stok olayı geldiğinde yalnızca etkilenen karar alt kümesini çözen, eski planı mümkün olduğunca koruyan ve değişiklik maliyetini raporlayan incremental replanning.
4. Bu yaklaşımın aynı veri kümelerinde statik optimizer ve tam yeniden hesaplama ile karşılaştırmalı, tekrarlanabilir performans kanıtı.

Bu dört nokta da şu anda **araştırma hipotezidir**; özgün oldukları ancak daha kapsamlı patent sınıflandırması, istem karşılaştırması ve akademik literatür taramasından sonra değerlendirilebilir.

## 4. Araştırma modeli

### 4.1 Karar değişkenleri

- x_i: i ürününden alınacak tam sayı paket/adet miktarı.
- y_s: s satıcısının seçilip seçilmediğini belirten ikili değişken.
- z_c: c kategorisinin ihtiyaç kapsamına dahil edilip edilmediğini belirten ikili değişken.
- r_i: katalog değişikliğinden sonra i ürününün korunması veya ikame edilmesi kararı.

### 4.2 Sert kısıtlar

- Bütçe: toplam ürün maliyeti + biliniyorsa teslimat/mağaza ücretleri bütçeyi aşamaz.
- Stok: seçilen miktar, aynı şube ve ürün/variant için rezerve edilmemiş gerçek kullanılabilir stoktan fazla olamaz.
- Satılabilirlik: pasif, silinmiş veya geçersiz ürünler seçilemez.
- Para birimi: farklı para birimleri kur ve zaman damgası doğrulanmadan aynı optimizasyonda karşılaştırılamaz.
- Alerjen: aktif rıza ve yeterli/doğrulanmış alerjen kaydı yoksa ürün güvenli kabul edilemez. Bilinmeyen veya eksik bilgi sessizce "uygun" sayılmaz.
- Beslenme: yalnızca doğrulanmış profil, doğru ölçüm temeli ve bilinen paket miktarı varsa besin kısıtları hesaplanır.
- Mahremiyet: sağlık tercihleri genel alışveriş akışından ayrılır; rıza iptalinde sağlık tabanlı kişiselleştirme durur.

### 4.3 Çok amaçlı hedefler

Ağırlıkları keyfî şekilde birleştirip tek bir "AI score" üretmek yerine hedefleri önceliklendireceğiz:

1. Sert kısıtların tamamını sağlamak.
2. Kullanıcının zorunlu ihtiyaçlarını ve kategori kapsamını karşılamak.
3. Toplam maliyeti ve toplam satıcı/teslimat yükünü azaltmak.
4. Tercih edilen ürünleri ve mevcut sepeti mümkün olduğunca korumak.
5. Gereksiz ürün değişimini ve karar dalgalanmasını azaltmak.

Birbiriyle çatışan hedefler için tek bir kazanan gizlenmeyecek; karşılaştırılabilir Pareto alternatifleri sunulacaktır.

## 5. Adaptif yeniden planlama

Her hesaplama, katalog ve stok görünümünün zaman damgalı bir snapshot kimliğiyle ilişkilendirilmelidir.

Bir fiyat veya stok değişikliği geldiğinde:
1. Değişen ürün/şube/variant belirlenir.
2. Etkilenen sepet kalemleri ve onlara bağlı kısıtlar bulunur.
3. Mevcut planın geçerliliği kontrol edilir.
4. Önce yerel ikame denenir; mümkün değilse ilgili plan bölümü yeniden çözülür.
5. Önceki ve yeni plan arasındaki maliyet, kapsam, satıcı ve ürün farkı hesaplanır.
6. Kullanıcıya neden değişiklik gerektiği ve alternatiflerin etkisi açıklanır.
7. Kullanıcı onaylamadan sipariş içeriği sessizce değiştirilmez.

Bu yaklaşımın başarısı, tam sepeti her seferinde baştan çözmeye göre hesaplama süresi ve plan kararlılığı ile karşılaştırılacaktır.

## 6. Satıcı tarafı araştırma uzantısı

Tüketici sepet motoru ile satıcı karar desteği aynı ürün veri modelini paylaşabilir; ancak hedefleri ayrı tutulmalıdır.

Satıcı modülü için araştırma:
- Ürün/şube bazında talep ve stok geçmişinden tahmin.
- Stok tükenme ve fazla stok riskinin açıklanması.
- Benzer ürün/variant ikamelerinin belirlenmesi.
- Önerilerin satış, bulunabilirlik ve fire/elde kalma ölçütleriyle değerlendirilmesi.

Yeterli tarihsel veri oluşmadan tahmin doğruluğu iddiası yapılmayacaktır. İlk sürümde tahmin, ölçülmüş bir model değil, deneysel iş paketi olarak kalır.

## 7. Deney tasarımı

### Karşılaştırma grupları
- B0: en ucuz ürünleri sırayla seçen basit baseline.
- B1: mevcut Pazora sezgisel üç stratejisi.
- B2: geliştirilecek kısıt tabanlı optimizasyon.
- B3: adaptif yeniden planlama.
- B4: kullanıcı tarafından manuel oluşturulmuş sepet (pilot verisi mevcut olduğunda).

### Senaryo aileleri
- Tek ve çok satıcılı kataloglar.
- Düşük/yüksek bütçe.
- Kısmi ve ani stok azalması.
- Fiyat artışı/indirim.
- Kategori kapsama çatışması.
- Bilinmeyen/eksik alerjen ve besin verisi.
- Rıza verilmemiş, verilmiş ve sonradan iptal edilmiş sağlık profili.
- Aynı ürünün farklı şube ve varyantları.

### Ölçümler
- Bütçe ihlali (hedef: 0).
- Kullanılabilir stok/rezervasyon ihlali (hedef: 0).
- Alerjen güvenlik kuralı ihlali (hedef: 0).
- İhtiyaç/kategori kapsama oranı.
- Aynı kapsam için toplam sepet maliyeti.
- Kullanılan satıcı ve teslimat sayısı.
- Plan üretme süresi (p50/p95).
- Değişiklik başına yeniden hesaplanan karar sayısı.
- Plan churn: kullanıcı onayı gerektiren ürün değişim oranı.
- Öneri kabul oranı ve kullanıcı tarafından geri alınan değişiklik oranı.

Tüm testler veri kümesi sürümü, algoritma sürümü, parametreler, random seed (sentetik veride), donanım ve sonuç dosyasıyla tekrar üretilebilir olmalıdır. Başarı eşikleri pilot öncesi belirlenir; sonuçlar sonradan seçilmez.

## 8. Ar-Ge iş paketleri

- WP1 — Data reliability: şube/variant bazlı stok, rezervasyon, paket ve fiyat zaman damgaları.
- WP2 — Constrained optimizer: doğrulanabilir kısıt modeli ve Pareto alternatifleri.
- WP3 — Safe personalization: rıza, doğrulanmış besin profili ve bilinmeyen alerjenlerin güvenli ele alınması.
- WP4 — Incremental replanning: snapshot, değişiklik tespiti, lokal yeniden çözüm ve onay akışı.
- WP5 — Retailer forecasting: yeterli geçmiş veriyle tahmin ve stok karar desteği.
- WP6 — Experimental validation: baseline kıyasları, pilot ve raporlama.

## 9. BİGG için savunulabilir anlatım

Pazora, çok satıcılı perakendede tüketici satın alma kararlarını ve satıcı stok kararlarını aynı katalog ekosisteminde desteklemeyi hedefleyen bir SaaS Ar-Ge ürünüdür. Ar-Ge odağı; doğrulanabilir çok kısıtlı sepet optimizasyonu, güvenilir kişiselleştirme, değişikliklere duyarlı yeniden planlama ve ölçülebilir karar kalitesidir.

**Şu anda kanıtlanmış olan:** çalışan çok stratejili sepet prototipi ve bütçe/stok kısıtlarını test eden başlangıç testleri.

**Henüz kanıtlanmamış olan:** matematiksel optimum, özgün algoritma, tahmin doğruluğu, tasarruf yüzdesi, kullanıcı kabul oranı veya rakip üstünlük.

Başvuruda bu ayrım açık tutulmalıdır. Patent veya literatür yeniliği iddiası için ayrıca sistematik prior-art taraması ve uzman değerlendirmesi gerekir.


## 6.1 İlk prototip: satıcı için fazla stok fırsatları

Dal: `feature/pazora-surplus-opportunities`

İlk uygulama deterministik ve yerel bir karar destek kuralıdır; harici LLM veya tahmin servisi çağırmaz. `MerchantSurplusOpportunityBuilder`, mevcut `MerchantProductSignal` alanlarından (mevcut stok, son 30 gün satışları ve önceki 30 gün satışları) olası fazla stok inceleme fırsatları üretir.

Kurallar:
- Son 30 günde satış yok, önceki 30 günde satış var: mevcut stok incelemeye alınır; güven seviyesi düşük olarak işaretlenir.
- Son 30 günlük satış hızına göre stok kapsamı en az 30 günse: 14 günlük talep tahmini düşülerek incelenecek fazla miktar hesaplanır.
- Stok sıfırsa veya iki dönemde de satış geçmişi yoksa fırsat üretilmez.
- Sonuçlar tahmini fazla miktara göre deterministik sıralanır.
- Her fırsat için son kullanma tarihi, saklama koşulları ve şube stoğu insan tarafından doğrulanmalıdır.

Önemli sınırlamalar:
- Ürün/parti bazlı son kullanma tarihi, bozulabilirlik ve saklama verisi mevcut sinyal modelinde bulunmadığından bu prototip yaklaşan son kullanma tarihini tespit etmez ve gıda israfını ölçmez.
- Tahmini 14 günlük talep, basit 30 günlük ortalamaya dayanır; ölçülmüş tahmin doğruluğu değildir.
- Öneri otomatik indirim, fiyat değişikliği, bağış veya stok hareketi yapmaz.
- Hane halkı talebiyle eşleştirme, tüketiciye yakınlık ve gerçek zamanlı şube/variant kullanılabilirliği sonraki entegrasyon iş paketleridir.
- Bu nedenle çıktı yalnızca mağaza yöneticisinin incelemesi için aday listesi olarak sunulmalıdır; gerçekleşmiş tasarruf veya önlenmiş atık iddiası değildir.

### Prototip testleri

Yeni testler şu durumları kapsar: yüksek stok kapsamı, son dönemde satışsız kalan stok, normal stok seviyeleri, satış geçmişi olmayan yeni ürünler ve geçersiz stok sinyalleri. Pilot öncesinde gerçek veriyle eşikler doğrulanmalı ve fazla stok sınıflandırmasının yanlış pozitif/negatif oranları raporlanmalıdır.


## 6.2 Seller workspace and API contract

The first surplus-review workflow is exposed through the authenticated seller endpoint:

`GET /api/seller/inventory/surplus-opportunities?businessId={guid}&branchId={optionalGuid}`

- The endpoint requires a selected `businessId` and checks `Permissions.Business.View` for that exact business against the authenticated user; a caller cannot read a business without that permission.
- If a branch is supplied, the repository verifies that it belongs to the same business and is active.
- Branch stock is aggregated across variant inventory rows using available quantity (physical quantity minus reservations); it is not taken from an arbitrary first row.
- The endpoint returns calculation time, method, scope, review opportunities, and explicit flags `isExpiryAware=false` and `isMeasuredWasteReduction=false`.
- The seller UI at `/surplus-opportunities` presents each candidate with stock, observed-sales-based 14-day demand estimate, excess estimate, confidence label, and a reminder to verify expiry/storage/branch stock.
- The seller must make the decision and create any campaign manually through the existing campaign workflow.

### API limitations and safeguards

- This is not an expiry-date, batch, temperature, or food-safety tracking system. Do not sell or donate food based solely on this signal.
- The current business-wide stock field is used when no branch is selected. For branch scope, available quantities from all product variants are aggregated at product level.
- The demand baseline is a simple trailing 30-day average; seasonality, day-of-week effects, weather, local events, and promotional lift are not modeled.
- Products without any sales in either comparison period are not classified as surplus because there is insufficient demand evidence.
- Low/Moderate are rule-based evidence labels, not statistically calibrated probabilities.
- No customer-facing surplus offer, household matching, automatic discount, inventory mutation, or waste-reduction metric is implemented in this increment.

### Next validation gate

Before a consumer-facing surplus offer is enabled, implement auditable batch-level inventory with expiry dates and quantity reconciliation, collect local household demand/consent signals, and run a controlled pilot. Evaluate sell-through before expiry, markdown recovery, unsold quantity, household savings, false-positive surplus flags, and food-safety incidents. Do not claim avoided waste until measured against a documented baseline.
