# Prova Voice Maker (Unity)

[Prova Voice Engine](https://github.com/BayBaris/Prova-Voice-Engine)'in oyunun içinde çalışan hâli: oyuncunun verdiği şarkıyı ve sözlerini hece hece, sözü yoksa nota nota haritaya çevirir. Python kurulmaz, ses bilgisayardan çıkmaz.

Hazırlanmış şarkıları yalnız çalacak oyuna bu paket gerekmez; onun için `com.baybaris.prova-voice` yeter.

## Kullanmak

```csharp
using var models = new OnnxModels(modelFolder);
var maker = new SongMaker(models);
var song = await Task.Run(() => maker.Make(left, right, clip.frequency, lyrics, Language.Of(lyrics), (step, part) => Show(step, part), cancel));
File.WriteAllText(path, song.ToJson(id, title, artist));
```

`Make` uzun sürer, ana iş parçacığında çağrılmaz. Yazdığı `map.json`'ı `SongMap` okur. `Doubtful` satırlar net duyulmamıştır, oyuncuya dinletilir.

Sözü olmayan şarkı `MakeWordless` ile hazırlanır; söz ve dil istemez, haritaya notaları ve üç zorluğun basışlarını yazar. Basılacak nota duyulmazsa `FormatException` verir.

Hazırlık üç adımda ilerler (`Stems`, `Letters`, `Placing`), sözsüz şarkıda iki (`Stems`, `Notes`); sürenin çoğu `Stems`'te, yani şarkıyı seslerine ayırmada geçer. Söz okunamıyorsa ayırma başlamadan `FormatException` gelir. `cancel` verilince çalışan model yarıda kesilir ve `OperationCanceledException` çıkar.

## Kartta mı, işlemcide mi

İş ekran kartında başlar; kart uygun değilse, boş belleği yetmiyorsa ya da çalışırken hata verirse kaldığı parçadan işlemciyle sürer. İşlemci çok daha yavaştır, oyuncuya söylemek için `Place` okunur ya da `PlaceChanged` dinlenir:

```csharp
models.PlaceChanged += place => Tell(place.Device, place.Problem);
```

| `Device` | `Problem` | Ne oldu |
|---|---|---|
| `Undecided` | `None` | Daha model açılmadı |
| `Card` | `None` | Ekran kartında çalışıyor |
| `Processor` | `NoCard` | Uygun ekran kartı yok ya da modeli açamadı |
| `Processor` | `LowMemory` | Kartın boş belleği yetmiyor ya da okunamadı |
| `Processor` | `Fault` | Kart çalışırken hata verdi |
| `Processor` | `None` | `useCard: false` ile işlemci istendi |

`Place` her iş parçacığından okunabilir. `PlaceChanged`, yavaş iş başlamadan önce ve hazırlığın kendi iş parçacığında gelir; orada Unity nesnesine dokunulmaz. İşlemciye geçen iş o `OnnxModels` kapanana kadar karta dönmez. Bilgisayarın belleği de yetmezse `InsufficientMemoryException` çıkar, iletisi oyuncuya gösterilebilir.

## Modeller

Modeller (şarkıyı ayıran `hear.onnx` ile `split.onnx`, harfleri duyan `tr.onnx` ile `en.onnx`, sözsüz şarkı için `pitches.onnx`) ve Windows kitaplıkları (`onnxruntime.dll`, `DirectML.dll`) büyük olduğu için depoda durmaz. Motorun klasöründe bir kez hazırlanır:

```powershell
uv run --extra models prova-voice models --fission "stem-fission"
```

`--fission`, [Stem Fission](https://github.com/facebookresearch/stem-fission)'ın `stem_fission` paketinin ve [v1-Small ağırlıklarının](https://huggingface.co/facebook/stem-fission) yan yana durduğu klasördür; ikisini de sen indirirsin. `hear.onnx` ile `split.onnx` hazırsa bu seçenek yazılmaz.

Komut modelleri deneme projesinin `StreamingAssets/ProvaVoice` klasörüne, kitaplıkları bu paketin `Plugins/x86_64` klasörüne yazar. Başka projede `--to` ile yer verilir.

Ekran kartı DirectML ile kullanılır, bu yüzden markası fark etmez; yalnız NVIDIA kartta denendi. Dört dakikalık bir şarkı RTX 4070 SUPER'da bir dakika kadar sürer ve kartta 3,3 GB boş yer ister; işlemcide aynı şarkı 20 dakikaya yaklaşır (12 iş parçacıklı bir masaüstünde, kısa parçadan hesapla). İki durumda da bilgisayarın 5 GB kadar belleğini kullanır. Yalnız 64 bit Windows desteklenir.

## Lisanslar

Şarkıyı ayıran Stem Fission Small'un kodu ve ağırlıkları MIT lisanslıdır (Meta Platforms); dinleyen yarısı, yine MIT lisanslı PupuM2D'den türemiştir. İkisinin metni [Licenses](Licenses/models.txt) klasöründedir; `models` komutu onları modellerin yanındaki `licenses` klasörüne de koyar, oyunla birlikte orada kalmalıdır. Modelin hangi kayıtlarla eğitildiği ve onların lisansı açıklanmamıştır. Türkçe harf modeli (`mpoyraz/wav2vec2-xls-r-300m-cv7-turkish`) CC BY 4.0'dır, adı anılır.
