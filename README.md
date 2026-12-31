# Prova Voice Engine

Bir şarkıyı ve sözlerini, ritim oyunlarının okuyacağı bir zaman haritasına çevirir: hangi satır, kelime ve hece ne zaman başlıyor, vuruşlar nerede. Sözsüz şarkıda hecelerin yerini notalar alır. Oyunun kuralını bilmez; hangi hecenin nota olacağına ve zorluğa haritayı okuyan oyun karar verir.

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

Tarayıcıda yalnız bu bilgisayardan açılan bir sayfa gelir: ses dosyası seçilir, sözü [LRCLIB](https://lrclib.net/) arşivinde adıyla aranır ya da yapıştırılır, araç satırları sese yerleştirir. Arşive yalnız şarkının ve söyleyenin adı gider; arşivin zamanları kullanılmaz, çünkü hece oyununa yetecek kadar tutmuyor. Sonra yalnız emin olmadığı satırları çalıp sorar. "Bütün satırlar" sayfasında her satır dinlenir, erkene ya da geçe alınır. Satırın içinde tek bir kelime kaymışsa ses çizimindeki çizgisinden, bitişi yanlışsa boyalı yerin sağ kenarından tutulup taşınır; bambaşka yere düşmüş satır, duyulduğu an basılarak yeniden aratılır. "Yavaş" açılınca şarkı, perdesi değişmeden, sözlere bir saniye kala 0,6 hıza iner; sözsüz yerler normal akar. Ses yüksekliği şarkı başlamadan da ayarlanır ve hatırlanır; ilk açılışta düşüktür. Sonuç `.lrc` olarak kaydedilir, oyuna gidecek harita ve ses de `songs/` altındaki şarkı klasöründe durur. Söz kutusu boş bırakılırsa şarkı [notalarla](#sözsüz-şarkı) hazırlanır.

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

### Sözsüz şarkı

Sözü olmayan ya da sözüne basılmayacak şarkıda harita notalardan çıkar:

```powershell
uv run prova-voice add "sarki.mp3" --wordless --to songs/sarki
```

Araç o an önde olan çalgının melodisini izler, üç zorluk için basılacak yerleri ve tuşları da seçer. Sözü olan şarkı için bu yolu seçme: heceler daha yerinde oturur, notalar yumuşak giren seslerde kayabilir.

Ekranda söz kutusunu boş bırakmak aynı işi yapar. Ekran, notaların başını net duyamadığı dört ölçülük yerleri (en çok sekiz) çalıp tıkların melodiyle birlikte olup olmadığını sorar. "Nota kâğıdı" sayfasında bütün şarkı satır satır görünür: satır dinlenir, 0,03 saniyelik adımlarla erkene ya da geçe alınır ya da susturulur; tek bir basış harfine tıklanarak kaldırılır ve geri konur. Düzeltme notaya yapıldığı için üç zorlukta birden geçerlidir. Seçilen notanın vuruşu duyulmuyorsa araç onun yerine yakındaki net bir sesi koyar; bu ses davul ya da bas da olabilir. Araç her kaymayı fark edemez: denenen beş şarkıda kaymış 20 yerin 13'ünü sordu, bu yüzden şarkıyı bir kere baştan sona dinle.

## Nasıl çalışır

Motorun yapısı [docs/engine-structure.html](docs/engine-structure.html), şarkının oyuna giriş yolu [docs/song-to-game.html](docs/song-to-game.html) dosyasında çizili.

1. Demucs, vokali ve davulu şarkıdan ayırır; oyunun içinde bu işi Stem Fission yapar.
2. Dilin wav2vec2 modeli, vokalin her 20 ms'sinde hangi harfin duyulduğunu olasılık olarak verir.
3. Söz zamansızsa satır başları, bütün söz tek seferde şarkıya dizilerek bulunur.
4. Sözlerin harfleri, sıraları bozulmadan bu olasılıklara en iyi uyan yere dizilir.
5. Aynı satırın tekrarları birbirini düzeltir.
6. Davuldan vuruşlar bulunur, kelimeler vuruşun en yakın bölmesine çekilir.
7. Kelimeler yazım kuralıyla hecelenir, heceler sesteki yükselişlere oturtulur. İngilizce kuralı sözlük kullanmaz, az rastlanan kelimede hece sayısı şaşabilir.
8. Her kelimenin bitişi, son hecesinin sesi en gürültülü yerinin 12 dB altına indiği ana konur; ses sürüyorsa kelime sıradakine kadar uzar.

Sözsüz şarkıda:

1. Demucs (oyunun içinde Stem Fission) davulu, bası ve vokali ayırır; geri kalan her şey tek ses sayılır. Vokal kanalı öne çıkmıyorsa orada bir çalgının kırıntısı vardır, geri kalana katılır.
2. Her seste 71 perdenin gücü hazır ses kalıplarıyla ölçülür, yükselen perde yeni notadır. Notanın başı sesteki ani girişe oturur, vuruşa çekilmez.
3. Aynı anda çalınanlar tek basış olur; üstte kalan belirgin ses melodi, altta kalan eşliktir.
4. Vuruşlar girişlerden ve notalardan aranır, hızlanan şarkı izlenir. Ölçü başı akorun ve basın değiştiği vuruştur.
5. Bölümler; akoru, tınısı, ses düzeyi ve çalma sıklığı benzeyen ölçülerden çıkar.
6. Üç zorluğun basışları öndeki sesin melodisinden seçilir. Zor'un basışı Orta'nınkinin 1,4 katını bulmuyorsa Zor'a aralardaki net duyulan notalar eklenir, Orta'nın zayıf ara notaları çıkar; Orta bu sırada Kolay'ın 1,15 katının altına inmez.

## Şarkı klasörü

| Dosya | Ne |
|---|---|
| `map.json` | Harita, oyuna gider |
| `audio.ogg` | Vorbis ses, oyuna gider |
| `song.json` | `title`, `artist`, `language` (`en` ya da `tr`); sözsüz şarkıda dil yerine `wordless` |
| `lyrics.lrc` | Satır başlarının zamanını taşıyan sözler |
| `lyrics.txt` | Söz düz metin verildiyse aslı; `lyrics.lrc` silinirse zamanlar yeniden bulunur |
| `source.*` | Verilen ses dosyası |
| `checks.json` | Ekranda bakılan yerler. Sözlü şarkıda satır ve kelime kaydırmaları ile elle verilen bitişler, sözsüz şarkıda dört ölçülük yerlerin kaydırması ve kaldırılan basışlar |
| `fixes.json` | İsteğe bağlı, elle verilen anlar |
| `patterns.json` | İsteğe bağlı, elle verilen vuruş kalıpları |
| `work/` | Ayrılmış sesler ve sözlü şarkıda harf olasılıkları; silinirse `map` yeniden üretir |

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

Sözsüz şarkıda `lines` ve `language` boştur, haritaya şunlar eklenir:

```json
{
  "beatTrust": 0.96, "barSize": 4, "bars": [0.61, 2.37],
  "sections": [{ "start": 0.0, "end": 16.17, "kind": "A" }],
  "leads": [{ "start": 0.0, "end": 45.0, "source": "other" }],
  "notes": [{
    "start": 4.308, "end": 5.494, "pitch": 67, "height": 0.62, "power": 0.8, "trust": 0.93,
    "source": "other", "lead": true, "melody": true, "long": true
  }],
  "charts": [{ "level": "medium", "keys": "DFJK", "presses": [{ "note": 9, "lane": 2, "start": 4.308, "end": 5.494 }] }]
}
```

| Alan | Ne |
|---|---|
| `beatTrust` | Vuruşların düzeni, 0 ile 1 arası; tempo iki katı ya da yarısı bulunduysa bunu göstermez |
| `barSize`, `bars` | Ölçüdeki vuruş sayısı ve ölçü başları; düzenli vuruş yoksa 0 ve boş |
| `sections` | Bölümler; benzeyenler aynı harfi alır |
| `leads` | Önde olan ses: `drums`, `bass`, `vocals` ya da geri kalan çalgılar için `other` |
| `pitch` | MIDI perdesi. Davulda perde yoktur: 36 kalın, 50 orta, 64 ince ses |
| `height` | Perdenin, o sesin şarkı boyunca gezdiği aralıktaki yeri, 0 ile 1 arası |
| `power`, `trust` | Notanın gücü ve başının ne kadar net duyulduğu |
| `lead`, `melody` | O an önde olan sesten mi, melodi mi eşlik mi |
| `long` | 0,8 saniye ve üstü |
| `charts` | Her zorlukta basılacak notalar ve tuşun soldan sırası. `end`, `start` değerinden büyükse basılı tutulur. Ekranda kaldırılan basış burada yoktur, notası `notes` içinde kalır |

`notes` şarkıyı anlatır, `charts` hazır bir öneridir: kendi zorluğunu kuran oyun onu okumaz. Ölçüleri `prova_voice/notes/chart.py` içindeki `LEVELS` tablosundadır.

Notaları bilinen sekiz üretilmiş parçada melodinin %89'u bulundu, bulunanların %99'u doğruydu. Gerçek kayıtta sonuç daha düşüktür: denenen üç şarkıda davul ve basa düşen basışların neredeyse hepsi, sese düşenlerin dörtte üçü gerçek bir girişe denk geldi. En zayıf olduğu yerler yumuşak giren ya da hızlı ve bağlı çalınan yaylılar (yarısı denk geldi), bozuk sesli gitar ve yoğun elektronik müziktir.

Alan eklemek sürümü değiştirmez; bir alanın adı ya da anlamı değişirse `version` artar.

### Oyuna giden ses

`audio.ogg`, haritayla aynı sıfır noktasından başlar. Elindeki sesi kendin dönüştüreceksen başına ve sonuna dokunma:

```powershell
ffmpeg -i sarki.mp3 -ar 44100 -c:a libvorbis -q:a 6 audio.ogg
```

Oyun motorunun içe aktarırken yaptığı sıkıştırma bu dosyanın dışındadır; ilk denemede kaymaya bak.

## Unity'de kullanmak

`unity/com.baybaris.prova-voice` haritayı okuyan, şarkıyı çalan ve kulağa gelen saniyeyi veren küçük bir pakettir; oyuna yapay zekâ taşımaz. Kurulumu ve örneği [kendi README'sinde](unity/com.baybaris.prova-voice/README.md) durur.

`unity/com.baybaris.prova-voice-maker` motorun oyunun içinde çalışan hâlidir: oyuncu kendi müzik dosyasını ve varsa sözünü verir, harita oyuncunun bilgisayarında çıkar. Modelleri ve kitaplıkları büyük olduğu için depoda durmaz, bir kez hazırlanır (yaklaşık 1,1 GB):

```powershell
uv run --extra models prova-voice models --fission "stem-fission"
```

`--fission`, oyunun içinde şarkıyı ayıran Stem Fission'ın kodunu ve ağırlıklarını taşıyan klasördür; nereden alınacağı [paketin README'sinde](unity/com.baybaris.prova-voice-maker/README.md) yazar. Bu araç ise Demucs ile ayırdığı için aynı şarkının iki haritası birebir aynı çıkmaz.

`unity/Demo` deneme sahnesidir: Unity Hub'da "Add project from disk" ile eklenir, `Assets/Demo/Demo.unity` açılıp Play'e basılır. `songs/` altındaki şarkıları listeler, heceler çizgiye gelince boşluk tuşuna basılır. "Şarkı ekle" ile oyunun içinde yeni şarkı hazırlanır (mp3, wav ya da Vorbis ogg; Opus ogg Unity'de açılmaz), kayan satırları düzeltilir.

Sözü olmayan şarkıda söz kutusu boş bırakılıp "Notalarla hazırla" denir. Notalar melodinin çizgisinde akar ve üstlerindeki harfle basılır: Kolay'da F ve J, Orta ve Zor'da D, F, J, K. Dört dakikalık şarkı hızlı bir ekran kartıyla bir dakika kadar, kartsız 20 dakikaya yakın sürer. Akıcılığa derlenmiş oyunda bakılmalı; editör, bilgisayar başka işle doluyken takılır.

## Yeni dil

`prova_voice/languages.py` içindeki `LANGUAGES` tablosuna harf modeli, harf tablosu, büyük harf ve heceleme kuralı eklenir. Hugging Face modeli `revision` ile tek bir sürüme sabitlenir; dosyaları sonradan değişse bile araç denetlenmiş sürümü indirir. Ağırlıklar kod çalıştırmaya izin vermeyen kipte (`weights_only`) açılır.

## Denetim

```powershell
uv run python tests/test_rules.py
```

```powershell
uv run python tests/test_notes.py
```

```powershell
uv run python tests/compare_expected.py
```

Sonuncusu `songs/` altındaki örnekleri yeniden işler, `expected.json` ile kelime, hece ve vuruş düzeyinde karşılaştırır. `songs/` telifli şarkı taşıdığı için depoya girmez.

Nota bulmanın ne kadar tuttuğu, notaları bilinen üretilmiş parçalarla ölçülür; `--split` verilirse sesler gerçekten ayrılarak:

```powershell
uv run python tests/measure_notes.py --seeds 101
```

## Katkı

Hata bildirimi, yeni dil ve düzeltme önerileri açık. Örnek olarak telifli şarkı ya da söz ekleme.

## Lisans

Kod [MIT](LICENSE) lisanslıdır. Araç çalışırken indirilen modeller kendi koşullarına bağlıdır; Demucs ağırlıklarının sayfasında lisans belirtilmemiştir, bu yüzden oyuna girmez. Oyunun içinde şarkıyı ayıran [Stem Fission](https://github.com/facebookresearch/stem-fission) (Meta) MIT lisanslıdır; hangi kayıtlarla eğitildiği ve onların lisansı açıklanmamıştır. Türkçe harf modeli [mpoyraz/wav2vec2-xls-r-300m-cv7-turkish](https://huggingface.co/mpoyraz/wav2vec2-xls-r-300m-cv7-turkish), CC BY 4.0 lisanslıdır. Şarkıların kullanım hakkı onları ekleyene aittir.
