import argparse
import sys
import tempfile
from pathlib import Path

from .archive import find_lyrics, split_name
from .languages import LANGUAGES, language_of
from .lyrics import read_rows
from .song_folder import add_song, prepare
from .sound import length_of, read_tags


def read_command():
    parser = argparse.ArgumentParser(prog="prova-voice", description="Şarkıyı ve sözlerini zaman haritasına çevirir: sözlüde hece hece, sözsüzde nota nota.")
    commands = parser.add_subparsers(dest="command", required=True)
    add = commands.add_parser("add", help="yeni şarkı ekler ve haritasını çıkarır")
    add.add_argument("audio", type=Path, help="şarkının ses dosyası")
    add.add_argument("lyrics", type=Path, nargs="?", help="satır zamanlı .lrc ya da düz metin sözler (verilmezse arşivde adıyla aranır)")
    add.add_argument("--to", type=Path, help="kurulacak şarkı klasörü (varsayılan: sesin yanında, şarkının adıyla)")
    add.add_argument("--title", help="şarkının adı (varsayılan: dosyadaki etiket)")
    add.add_argument("--artist", help="sanatçı (varsayılan: dosyadaki etiket)")
    add.add_argument("--language", choices=LANGUAGES, help="varsayılan: sözün harflerinden anlaşılır")
    add.add_argument("--wordless", action="store_true", help="şarkının sözü yok ya da sözüne basılmayacak: harita notalardan çıkar")
    add.add_argument("--vocals", type=Path, help="elde ayrı vokal kaydı varsa")
    add.add_argument("--drums", type=Path, help="elde ayrı davul kaydı varsa")
    again = commands.add_parser("map", help="var olan şarkı klasörünün haritasını yeniden çıkarır")
    again.add_argument("folder", type=Path)
    screen = commands.add_parser("screen", help="şarkı ekleme ve düzeltme ekranını tarayıcıda açar")
    screen.add_argument("--songs", type=Path, default=Path("songs"), help="şarkı klasörlerinin durduğu yer (varsayılan: songs)")
    screen.add_argument("--port", type=int, default=0, help="varsayılan: boş olan bir kapı")
    screen.add_argument("--quiet", action="store_true", help="tarayıcıyı kendiliğinden açma")
    models = commands.add_parser("models", help="Unity'nin içinde çalışan motorun modellerini ve kitaplıklarını hazırlar")
    models.add_argument("--to", type=Path, default=Path("unity/Demo/Assets/StreamingAssets/ProvaVoice"), help="modellerin yazılacağı klasör (varsayılan: deneme projesi)")
    models.add_argument("--libraries", type=Path, default=Path("unity/com.baybaris.prova-voice-maker/Plugins/x86_64"), help="kitaplıkların yazılacağı klasör (varsayılan: paketin içi)")
    models.add_argument("--fission", type=Path, help="Stem Fission'ın stem_fission paketini ve v1-Small ağırlıklarını taşıyan klasör (verilmezse klasördeki ses ayırma modelleri kalır)")
    return parser.parse_args()


def fetch_lyrics(options, target):
    """Sözü verilmeyen şarkının sözünü arşivden bulup dosyaya yazar."""
    known = read_tags(options.audio)
    if not all(known):
        known = split_name(known[0] or options.audio.stem)
    options.title, options.artist = options.title or known[0], options.artist or known[1]
    if not options.artist:
        raise ValueError("söz arşivde aranamadı: söyleyenin adı bilinmiyor, --artist ile ver")
    lyrics = find_lyrics(options.title, options.artist, length_of(options.audio))
    if not lyrics:
        raise ValueError(f"söz arşivde yok: {options.artist}, {options.title}. Sözü bir .txt dosyasına yazıp komuta ekle ya da söz yerine notalara basılsın diye --wordless ver")
    target.write_text(lyrics, encoding="utf-8")
    print(f"söz arşivden alındı: {len(lyrics.splitlines())} satır, {options.artist}, {options.title}")
    return target


def main():
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    options = read_command()
    try:
        if options.command == "screen":
            from .screen import open_screen
            return open_screen(options.songs, options.port, not options.quiet)
        if options.command == "models":
            from .export import export_models, fetch_libraries
            fetch_libraries(options.libraries)
            return export_models(options.to, options.fission)
        if options.command == "add":
            stems = {name: path for name, path in (("vocals", options.vocals), ("drums", options.drums)) if path}
            if options.wordless and options.lyrics:
                raise ValueError("--wordless söz dosyasıyla birlikte verilmez")
            with tempfile.TemporaryDirectory() as place:
                lyrics = None if options.wordless else options.lyrics or fetch_lyrics(options, Path(place) / "lyrics.txt")
                language = options.language or lyrics and language_of("\n".join(read_rows(lyrics)))
                folder = add_song(options.audio, lyrics, options.to, options.title, options.artist, language, stems)
        else:
            folder = options.folder
        folder = folder.resolve()
        prepare(folder)
        from .mapper import map_song
        _, faults, left_out = map_song(folder)
    except FileNotFoundError as error:
        sys.exit(f"dosya yok: {error.filename}")
    except ValueError as error:
        sys.exit(str(error))
    for fault in faults:
        print("kusur:", fault)
    if left_out:
        print(f"haritaya girmeyen {len(left_out)} kelime (ses sönmüş ya da sıradaki satır başlamış):", "; ".join(left_out))
    print(folder / "map.json")


if __name__ == "__main__":
    main()
