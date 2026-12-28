# Prova Voice Engine

Bir şarkıyı ve sözlerini, ritim oyunlarının okuyacağı bir zaman haritasına çevirir: hangi satır, kelime ve hece ne zaman başlıyor, vuruşlar nerede. Oyunun kuralını bilmez; hangi hecenin nota olacağına ve zorluğa haritayı okuyan oyun karar verir.

Çıktısı düz JSON ve Vorbis ses olduğu için Unity, Unreal, Godot ya da web fark etmez. İngilizce ve Türkçe sözlerle çalışır. Kalanlar [PLAN.md](PLAN.md) dosyasında.

## Kurulum

[uv](https://docs.astral.sh/uv/) ve [ffmpeg](https://ffmpeg.org/) gerekir. Python'u ve kitaplıkları `uv` kurar:

```powershell
uv sync
```

Windows ve Linux'ta ortam 4,5 GB kadar yer tutar, çünkü PyTorch NVIDIA desteğiyle gelir. Modeller ilk şarkıda iner. NVIDIA ekran kartı yoksa araç işlemciyle çalışır, ayırma çok daha uzun sürer.

## Şarkı eklemek

Bir ses dosyası yeter; sözü araç bulur, bulamazsa sen verirsin. Ekranla eklemek için:

```powershell
uv run prova-voice screen
```

Tarayıcıda yalnız bu bilgisayardan açılan bir sayfa gelir: ses dosyası seçilir, sözü [LRCLIB](https://lrclib.net/) arşivinde adıyla aranır ya da yapıştırılır, araç satırları sese yerleştirir. Arşive yalnız şarkının ve söyleyenin adı gider; arşivin zamanları kullanılmaz, çünkü hece oyununa yetecek kadar tutmuyor. Sonra yalnız emin olmadığı satırları çalıp sorar. "Bütün satırlar" sayfasında her satır dinlenir, erkene ya da geçe alınır. Satırın içinde tek bir kelime kaymışsa ses çizimindeki çizgisinden, bitişi yanlışsa boyalı yerin sağ kenarından tutulup taşınır; bambaşka yere düşmüş satır, duyulduğu an basılarak yeniden aratılır. "Yavaş" açılınca şarkı, perdesi değişmeden, sözlere bir saniye kala 0,6 hıza iner; sözsüz yerler normal akar. Ses yüksekliği şarkı başlamadan da ayarlanır ve hatırlanır; ilk açılışta düşüktür. Sonuç `.lrc` olarak kaydedilir, oyuna gidecek harita ve ses de `songs/` altındaki şarkı klasöründe durur.

Araç her kaymayı fark edemez: denenen yedi şarkıda, sözleri düz metin verilince kaymış 39 satırın 26'sını sordu. Baştan sona bir kere dinlemek iyi olur.

Komutla eklemek için:

```powershell
uv run prova-voice add "sarki.mp3" --to songs/sarki
```

Sözü kendin vereceksen:

```powershell
uv run prova-voice add "sarki.mp3" "sarki.lrc" --to songs/sarki
```

Söz, satır zamanlı bir `.lrc` ya da düz metin (`.txt`) olabilir. Düz metinde araç satır başlarını sesten bulur, `lyrics.lrc` dosyasına yazar ve dinlenmesi iyi olacak satırları listeler. Kayan bir satır olursa oradaki zamanı düzeltip `map` komutunu çalıştırmak yeter. Söz, şarkıda söylendiği sırayla ve tekrarlarıyla yazılmalı; `[Nakarat]` gibi başlıklar atlanır.

Tek sesle söylenen örnek şarkıda düz metin, zamanlı dosyayla aynı sonucu verdi. Geri vokallerin sözün üstüne bindiği şarkıda satır kayabilir; elde `.lrc` varsa onu ver.

Dil sözün harflerinden anlaşılır, yanlışsa `--language tr` ya da `--language en` eklenir. Şarkının ve sanatçının adı dosyanın etiketinden, etiket yoksa "Söyleyen - Şarkı" biçimindeki dosya adından gelir; `--title` ve `--artist` ile değiştirilir. Vokal ya da davul kaydı elde ayrıca varsa `--vocals` ve `--drums` ile verilir, ikisi de verilirse ayırma adımı atlanır. Bu kayıtlar şarkıyla aynı anda başlamalı ve aynı uzunlukta olmalıdır.

Düzeltmelerden sonra haritayı yeniden çıkarmak için:

```powershell
uv run prova-voice map songs/sarki
```

Harita bozuk bir yer taşıyorsa sonunda `kusur:` satırları çıkar. Şarkı sönerken duyulmayan ya da sıradaki satırla çakışan kelimeler haritaya girmez, araç bunları da listeler.

## Nasıl çalışır

Motorun yapısı [docs/engine-structure.html](docs/engine-structure.html), şarkının oyuna giriş yolu [docs/song-to-game.html](docs/song-to-game.html) dosyasında çizili.

1. Demucs, vokali ve davulu şarkıdan ayırır.
2. Dilin wav2vec2 modeli, vokalin her 20 ms'sinde hangi harfin duyulduğunu olasılık olarak verir.
3. Söz zamansızsa satır başları, bütün söz tek seferde şarkıya dizilerek bulunur.
4. Sözlerin harfleri, sıraları bozulmadan bu olasılıklara en iyi uyan yere dizilir.
5. Aynı satırın tekrarları birbirini düzeltir.
6. Davuldan vuruşlar bulunur, kelimeler vuruşun en yakın bölmesine çekilir.
7. Kelimeler yazım kuralıyla hecelenir, heceler sesteki yükselişlere oturtulur. İngilizce kuralı sözlük kullanmaz, az rastlanan kelimede hece sayısı şaşabilir.
8. Her kelimenin bitişi, son hecesinin sesi en gürültülü yerinin 12 dB altına indiği ana konur; ses sürüyorsa kelime sıradakine kadar uzar.

## Şarkı klasörü

| Dosya | Ne |
|---|---|
| `map.json` | Harita, oyuna gider |
| `audio.ogg` | Vorbis ses, oyuna gider |
| `song.json` | `title`, `artist`, `language` (`en` ya da `tr`) |
| `lyrics.lrc` | Satır başlarının zamanını taşıyan sözler |
| `lyrics.txt` | Söz düz metin verildiyse aslı; `lyrics.lrc` silinirse zamanlar yeniden bulunur |
| `source.*` | Verilen ses dosyası |
| `checks.json` | Ekranda bakılan satırlar, satır ve kelime kaydırmaları, elle verilen bitişler |
| `fixes.json` | İsteğe bağlı, elle verilen anlar |
| `patterns.json` | İsteğe bağlı, elle verilen vuruş kalıpları |
| `work/` | Ayrılmış sesler ve harf olasılıkları; silinirse `map` yeniden üretir |

`fixes.json` satırı saniyesiyle, kelimeyi yazısıyla bulur; birden çok hece için liste verilir:

```json
{ "34.40": { "tomorrow": [36.27, 36.66, 37.8] } }
```

`checks.json`, `fixes.json` ve `patterns.json` haritadan ayrı durur, harita yeniden üretilince korunur. Ekranda bakılan satır, motor sonradan başka yer bulsa bile elle bırakılan anda başlar.

## Harita biçimi

```json
{
  "format": "song-map", "version": 1,
  "id": "ornek", "title": "Örnek", "artist": "Biri", "language": "en",
  "duration": 251.668,
  "beats": [0.212, 0.782, 1.352],
  "beatParts": 4,
  "lines": [{
    "start": 36.27, "end": 38.712,
    "words": [{
      "text": "tomorrow", "start": 36.27, "end": 38.712, "trust": 1.0,
      "syllables": [
        { "text": "to", "start": 36.27, "end": 36.66 },
        { "text": "mor", "start": 36.66, "end": 37.8 },
        { "text": "row", "start": 37.8, "end": 38.712 }
      ]
    }]
  }]
}
```

- Bütün anlar saniyedir. Sıfır noktası, şarkı dosyasını `ffmpeg` çözdüğünde çıkan ilk örnektir; `work/` içindeki sesler de o örnekle başlar. Sesin başı kırpılırsa ya da başına sessizlik eklenirse harita kayar.
- `beatParts`: sözler vuruşu kaça bölüyor (4, üçlemeli şarkıda 3).
- `trust`: harf modelinin kelimeyi ne kadar net duyduğu, 0 ile 1 arası. Elle verilen kelimede 1'dir. Düşük değer yanlış demek değil, dinlenip bakılmalı demektir.
- Hecelerin metinleri yan yana gelince kelimeyi verir. Her hecenin süresi vardır; oyun, basılı tutulacak heceyi ve süresini `end - start` farkından çıkarır.
- İlk vuruş sıfırdan biraz küçük olabilir.
- İç içe dizi yerine adlı alanlar kullanılır; Unity'nin `JsonUtility`'si doğrudan okuyabilsin diye.

Alan eklemek sürümü değiştirmez; bir alanın adı ya da anlamı değişirse `version` artar.

### Oyuna giden ses

`audio.ogg`, haritayla aynı sıfır noktasından başlar. Elindeki sesi kendin dönüştüreceksen başına ve sonuna dokunma:

```powershell
ffmpeg -i sarki.mp3 -ar 44100 -c:a libvorbis -q:a 6 audio.ogg
```

Oyun motorunun içe aktarırken yaptığı sıkıştırma bu dosyanın dışındadır; ilk denemede kaymaya bak.

## Unity'de kullanmak

`unity/com.baybaris.prova-voice` haritayı okuyan, şarkıyı çalan ve kulağa gelen saniyeyi veren küçük bir pakettir; oyuna yapay zekâ taşımaz. Kurulumu ve örneği [kendi README'sinde](unity/com.baybaris.prova-voice/README.md) durur.

`unity/com.baybaris.prova-voice-maker` motorun oyunun içinde çalışan hâlidir: oyuncu kendi müzik dosyasını ve sözünü verir, harita oyuncunun bilgisayarında çıkar. Modelleri ve kitaplıkları büyük olduğu için depoda durmaz, bir kez hazırlanır (yaklaşık 700 MB):

```powershell
uv run --extra models prova-voice models
```

`unity/Demo` deneme sahnesidir: Unity Hub'da "Add project from disk" ile eklenir, `Assets/Demo/Demo.unity` açılıp Play'e basılır. `songs/` altındaki şarkıları listeler, heceler çizgiye gelince boşluk tuşuna basılır. "Şarkı ekle" ile oyunun içinde yeni şarkı hazırlanır, kayan satırları düzeltilir.

## Yeni dil

`prova_voice/languages.py` içindeki `LANGUAGES` tablosuna harf modeli, harf tablosu, büyük harf ve heceleme kuralı eklenir. Hugging Face modeli `revision` ile tek bir sürüme sabitlenir; dosyaları sonradan değişse bile araç denetlenmiş sürümü indirir. Ağırlıklar kod çalıştırmaya izin vermeyen kipte (`weights_only`) açılır.

## Denetim

```powershell
uv run python tests/test_rules.py
```

```powershell
uv run python tests/compare_expected.py
```

İkincisi `songs/` altındaki örnekleri yeniden işler, `expected.json` ile kelime, hece ve vuruş düzeyinde karşılaştırır. `songs/` telifli şarkı taşıdığı için depoya girmez.

## Katkı

Hata bildirimi, yeni dil ve düzeltme önerileri açık. Örnek olarak telifli şarkı ya da söz ekleme.

## Lisans

Kod [MIT](LICENSE) lisanslıdır. Araç çalışırken indirilen modeller kendi koşullarına bağlıdır; Demucs ağırlıklarının sayfasında lisans belirtilmemiştir. Türkçe harf modeli [mpoyraz/wav2vec2-xls-r-300m-cv7-turkish](https://huggingface.co/mpoyraz/wav2vec2-xls-r-300m-cv7-turkish), CC BY 4.0 lisanslıdır. Şarkıların kullanım hakkı onları ekleyene aittir.
