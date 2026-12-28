# Plan

Amaç: Prova'daki gibi hece hece oynanan ritim oyunlarına, Unity'de ve başka motorlarda, Türkçe ve İngilizce şarkı hazırlamak.

- **1.7 Sözsüz ekleme:** söz verilmeden, yalnız ses dosyasıyla şarkı eklemek. Söz LRCLIB arşivinden adıyla aranır; arşivin zamanı kullanılmaz (hece oyununa yetecek kadar tutmuyor), yalnız metni alınır. Arşivde yoksa söz kullanıcıdan istenir.
- **3.2 Davul ve melodi:** sözsüz şarkılar için ek katmanlar.
- **3.3 Kendin ekle:** oyuncu şarkıyı YouTube bağlantısı ya da kendi müzik dosyasıyla getirir. Hazır harita varsa hemen oynar; yoksa sözü arşivden gelir ya da oyuncu yapıştırır (.lrc de olur), zamanını şarkıyı dinlerken basarak verir ve kayan satırı düzeltir. Geliştiriciyi beklemez. Müzik dosyası varsa zamanı motor da verebilir; YouTube sesi vermediği için bağlantıda bu yol yoktur. Motorun modelleri ONNX'e çevrilip her markanın ekran kartıyla çalıştırılabiliyor (DirectML'de çizge birleştirme kapalı olmalı, açıkken ses ayırma bozuk sonuç veriyor); NVIDIA'da, AMD'de ve kartsız denendi, bir şarkının 252 hecesinden 250'si bugünkü haritayla aynı yere düştü. Modeller ve çalıştırıcı yaklaşık 700 MB; Türkçe harf modeli 8 bit saklanabiliyor, İngilizcesi 8 bitte kelime kaçırdığı için yarım duyarlıkta kalır. Müzik dosyasıyla ekleme deneme sahnesinde çalışıyor; bağlantıyla ekleme yalnız web denemesinde var. Oyuna bağlamak Prova'nın kendi işidir. Satıştan önce YouTube'un oynatıcı kuralları, arşivin ticari kullanım koşulu ve sözlerin izni netleşir.

Satılacak oyunda şarkıların kullanım izni gerekir. Demucs'un kodu MIT, ağırlıklarının lisansı README'sinde belirtilmemiş; ayırma adımı bu yüzden değiştirilebilir kurulur. Ağırlıklar oyunla dağıtılacaksa bu izin önce netleşir. Türkçe harf modeli CC BY 4.0'dır, oyunda adı anılır.
