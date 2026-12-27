import argparse
import sys
from pathlib import Path

from .languages import LANGUAGES
from .song_folder import add_song, prepare


def read_command():
    parser = argparse.ArgumentParser(prog="prova-voice", description="Şarkıyı ve sözlerini hece hece zaman haritasına çevirir.")
    commands = parser.add_subparsers(dest="command", required=True)
    add = commands.add_parser("add", help="yeni şarkı ekler ve haritasını çıkarır")
    add.add_argument("audio", type=Path, help="şarkının ses dosyası")
    add.add_argument("lyrics", type=Path, help="satır zamanlı .lrc ya da düz metin sözler")
    add.add_argument("--to", type=Path, help="kurulacak şarkı klasörü (varsayılan: sesin yanında, şarkının adıyla)")
    add.add_argument("--title", help="şarkının adı (varsayılan: dosyadaki etiket)")
    add.add_argument("--artist", help="sanatçı (varsayılan: dosyadaki etiket)")
    add.add_argument("--language", choices=LANGUAGES, default="en")
    add.add_argument("--vocals", type=Path, help="elde ayrı vokal kaydı varsa")
    add.add_argument("--drums", type=Path, help="elde ayrı davul kaydı varsa")
    again = commands.add_parser("map", help="var olan şarkı klasörünün haritasını yeniden çıkarır")
    again.add_argument("folder", type=Path)
    screen = commands.add_parser("screen", help="şarkı ekleme ve düzeltme ekranını tarayıcıda açar")
    screen.add_argument("--songs", type=Path, default=Path("songs"), help="şarkı klasörlerinin durduğu yer (varsayılan: songs)")
    screen.add_argument("--port", type=int, default=0, help="varsayılan: boş olan bir kapı")
    screen.add_argument("--quiet", action="store_true", help="tarayıcıyı kendiliğinden açma")
    return parser.parse_args()


def main():
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    options = read_command()
    try:
        if options.command == "screen":
            from .screen import open_screen
            return open_screen(options.songs, options.port, not options.quiet)
        if options.command == "add":
            stems = {name: path for name, path in (("vocals", options.vocals), ("drums", options.drums)) if path}
            folder = add_song(options.audio, options.lyrics, options.to, options.title, options.artist, options.language, stems)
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
