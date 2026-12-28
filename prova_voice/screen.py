import json
import os
import re
import shutil
import sys
import tempfile
import threading
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, quote, unquote, urlsplit

from .archive import find_lyrics, split_name
from .ends import LEAST
from .languages import LANGUAGES, language_of
from .lyrics import read_lyrics, restamp
from .mapper import map_song
from .notes import review as notes
from .review import apply_checks, doubtful_lines, follow_checks, match_checks, read_checks, vocal_shape, write_checks
from .song_folder import SOUNDS, add_song, plain_name, prepare
from .song_map import write_map
from .sound import length_of, read_tags
from .voice import listen

LARGEST = 400 * 1024 * 1024
PAGE = Path(__file__).with_name("screen.html")
RULES = ("default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline' https://fonts.googleapis.com; "
         "font-src https://fonts.gstatic.com; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'")


class Desk:
    """Ekranın arkasındaki şarkı klasörleri ve o an süren iş."""

    def __init__(self, songs):
        self.songs = songs
        self.lock = threading.Lock()
        self.work = {"running": False, "step": "", "error": "", "name": ""}
        self.shapes = {}
        self.uploads = Path(tempfile.mkdtemp(prefix="prova-voice-"))

    def close(self):
        shutil.rmtree(self.uploads, ignore_errors=True)

    def folder(self, name):
        folder = self.songs / name
        if not re.fullmatch(r"[a-z0-9-]+", name) or not (folder / "song.json").is_file():
            raise LookupError(name)
        return folder

    def list_songs(self):
        found = []
        for path in sorted(self.songs.glob("*/song.json")):
            if re.fullmatch(r"[a-z0-9-]+", path.parent.name) and (path.parent / "map.json").exists() and (path.parent / "audio.ogg").exists():
                about = json.loads(path.read_text(encoding="utf-8"))
                found.append({"name": path.parent.name, "title": about["title"], "artist": about["artist"]})
        return found

    def keep_upload(self, name, stream, length):
        suffix = Path(name).suffix.lower()
        if suffix not in SOUNDS:
            raise ValueError(f"Bu dosya türü açılamıyor. Olanlar: {', '.join(SOUNDS)}")
        if not 0 < length <= LARGEST:
            raise ValueError("Ses dosyası boş ya da 400 MB'tan büyük.")
        for old in self.uploads.iterdir():
            old.unlink()
        # Etiketsiz şarkının adı dosyanın adından gelir.
        target = self.uploads / (re.sub(r"[^\w \-]+", " ", Path(name).stem).strip()[:80] + suffix)
        with target.open("wb") as file:
            while length:
                piece = stream.read(min(length, 1 << 20))
                if not piece:
                    raise ValueError("Dosya yarım geldi, yeniden dene.")
                file.write(piece)
                length -= len(piece)
        title, artist = read_tags(target)
        if not (title and artist):
            title, artist = split_name(title or Path(name).stem)
        return {"title": title, "artist": artist}

    def sound(self):
        audio = next(self.uploads.glob("*.*"), None)
        if not audio:
            raise ValueError("Önce ses dosyasını seç.")
        return audio

    def search(self, title, artist):
        """Yüklenen şarkının sözü arşivde varsa metni ve dili; yoksa ikisi de boş."""
        if not title or not artist:
            raise ValueError("Aramak için şarkının ve söyleyenin adını yaz.")
        lyrics = find_lyrics(title, artist, length_of(self.sound()))
        return {"lyrics": lyrics, "language": lyrics and language_of(lyrics)}

    def start(self, lyrics, language, title, artist):
        """Yüklenen şarkıyı işlemeye başlar; söz boşsa şarkı notalarla hazırlanır."""
        audio = self.sound()
        if lyrics.strip() and language not in LANGUAGES:
            raise ValueError("Bu dil yok.")
        with self.lock:
            if self.work["running"]:
                raise ValueError("Bir şarkı zaten işleniyor.")
            self.work = {"running": True, "step": "şarkı açılıyor", "error": "", "name": ""}
        threading.Thread(target=self.run, args=(audio, lyrics, language, title, artist), daemon=True).start()

    def run(self, audio, lyrics, language, title, artist):
        tell = lambda step: self.work.update(step=step)
        folder = None
        try:
            with tempfile.TemporaryDirectory() as place:
                text = None
                if lyrics.strip():
                    text = Path(place) / "sozler.txt"
                    text.write_text(lyrics, encoding="utf-8")
                folder = add_song(audio, text, self.free_folder(audio, title), title or None, artist or None, language)
            prepare(folder, tell)
            tell("heceler yerleştiriliyor" if text else "notalar çıkarılıyor")
            map_song(folder)
            self.work.update(running=False, name=folder.name)
        except Exception as error:
            if folder:
                shutil.rmtree(folder, ignore_errors=True)
            self.work.update(running=False, error=str(error) if isinstance(error, ValueError) else f"Beklenmeyen hata: {error!r}")

    def free_folder(self, audio, title):
        name = plain_name(title or read_tags(audio)[0] or audio.stem)
        return next(folder for number in range(1, 1000) if not (folder := self.songs / (name if number == 1 else f"{name}-{number}")).exists())

    def show(self, name):
        folder = self.folder(name)
        song = read_map(folder)
        if is_wordless(folder):
            placed, checks = read_placed(folder), read_checks(folder)
            seen = notes.match_phrases(placed, checks)
            doubts = [index for index in notes.doubtful_phrases(placed) if index not in seen]
            return {"song": song, "rows": notes.correct(placed, checks)[1], "doubts": doubts, "folder": str(folder)}
        voice, shape = self.hear(folder)
        seen = match_checks(read_placed(folder), read_checks(folder))
        doubts = [index for index in doubtful_lines(song, voice) if index not in seen]
        return {"song": song, "shape": shape, "doubts": doubts, "folder": str(folder)}

    def hear(self, folder):
        """Şarkının vokali ve ekrandaki çizimi; dosya değişmedikçe bir kez okunur."""
        stamp = (folder / "work/vocals.wav").stat().st_mtime
        if self.shapes.get(folder.name, (None,))[0] != stamp:
            self.shapes[folder.name] = stamp, listen(folder / "work/vocals.wav"), vocal_shape(folder)
        return self.shapes[folder.name][1:]

    def check(self, name, index, by=0.0, at=None, long=None):
        """Satırı bakılmış sayar, istenirse satırı ya da içindeki bir kelimeyi kaydırır; haritanın yeni hâlini verir.

        long, kelimenin son hecesinin başından kaç saniye sonra biteceğidir."""
        if not abs(by) <= 5:
            raise ValueError("Kaydırma en çok 5 saniye olabilir.")
        if long is not None and (at is None or not LEAST <= long <= 60):
            raise ValueError("Kelime bu kadar kısa ya da uzun olamaz.")
        with self.lock:
            folder = self.folder(name)
            song, checks = read_placed(folder), read_checks(folder)
            line = pick(song["lines"], index)
            word = None if at is None else pick(line["words"], at)
            lost = len(follow_checks(read_placed(folder), checks))
            check = match_checks(song, checks).get(index)
            if not check:
                check = {"start": line["start"], "by": 0.0}
                checks.append(check)
            if word:
                moves = check.setdefault("words", [])
                move = next((move for move in moves if move["word"] == at), None)
                if not move:
                    move = {"word": at, "text": word["text"], "by": 0.0}
                    moves.append(move)
                move["by"] = round(move["by"] + by, 3)
                if long is not None:
                    move["long"] = round(long, 3)
            else:
                check["by"] = round(check["by"] + by, 3)
            if len(apply_checks(song, checks, self.hear(folder)[0])) > lost:
                raise ValueError(f"{'Kelime' if word else 'Satır'} daha fazla kaymıyor, komşusunun sözüne giriyor.")
            write_checks(folder, checks)
            write_map(folder / "map.json", song)
            return {"song": song}

    def check_notes(self, name, index, by=0.0, note=None, silent=None):
        """Parçayı bakılmış sayar; istenirse notalarını kaydırır, bütün basışlarını susturur ya da geri koyar, tek basışı kaldırır ya da geri koyar."""
        if not abs(by) <= 1:
            raise ValueError("Kaydırma en çok 1 saniye olabilir.")
        with self.lock:
            folder = self.folder(name)
            if not is_wordless(folder):
                raise ValueError("Bu şarkı notalarla değil, sözlerle hazırlandı.")
            placed, checks = read_placed(folder), read_checks(folder)
            phrase = pick(notes.cut_phrases(placed), index)
            lost = len(notes.correct(placed, checks)[2])
            check = notes.match_phrases(placed, checks).get(index)
            if not check:
                check = {"start": phrase["start"], "by": 0.0}
                checks.append(check)
            check["by"] = round(check["by"] + by, 3)
            if note is not None:
                notes.toggle_press(placed, index, check, note)
            if silent is not None:
                check.pop("gone", None)
                check["silent"] = bool(silent)
            song, rows, left = notes.correct(placed, checks)
            if len(left) > lost:
                raise ValueError("Basışlar daha fazla kaymıyor, komşu basışa giriyor." if by else "Geri konamıyor, komşu basış oraya kaymış.")
            write_checks(folder, checks)
            write_map(folder / "map.json", song)
            return {"song": song, "rows": rows}

    def place(self, name, index, at):
        """Satırı, elle gösterilen anın çevresinde yeniden aratır."""
        with self.lock:
            folder = self.folder(name)
            song, checks = read_map(folder), read_checks(folder)
            pick(song["lines"], index)
            language = LANGUAGES[song["language"]]
            lyrics = folder / "lyrics.lrc"
            marks = [start for start, words in read_lyrics(lyrics, language) if words]
            if not (marks[index - 1] if index else -1) < at < (marks[index + 1] if index + 1 < len(marks) else song["duration"]):
                raise ValueError("Burası komşu satırın yeri. Önce kaymış olan komşu satırı düzelt.")
            before = lyrics.read_text(encoding="utf-8-sig"), song, read_placed(folder)
            old = match_checks(before[2], checks).get(index)
            lyrics.write_text(restamp(lyrics, [at if i == index else None for i in range(len(marks))], language), encoding="utf-8")
            write_checks(folder, [check for check in checks if check is not old])
            try:
                map_song(folder)
            except Exception:
                lyrics.write_text(before[0], encoding="utf-8")
                write_map(folder / "map.json", before[1])
                write_map(folder / "work/placed.json", before[2])
                write_checks(folder, checks)
                raise
        return self.show(name)

    def lyrics_file(self, name):
        """Satır başları haritadaki son hâline getirilmiş .lrc metni."""
        folder = self.folder(name)
        song = read_map(folder)
        return song["title"], restamp(folder / "lyrics.lrc", [line["start"] for line in song["lines"]], LANGUAGES[song["language"]])


def is_wordless(folder):
    return bool(json.loads((folder / "song.json").read_text(encoding="utf-8")).get("wordless"))


def read_map(folder):
    return json.loads((folder / "map.json").read_text(encoding="utf-8"))


def read_placed(folder):
    """Elle verilen kaydırmalar işlenmeden önceki harita; kaydırmalar her seferinde bunun üstüne uygulanır."""
    path = folder / "work/placed.json"
    if not path.exists():
        if is_wordless(folder) and not read_checks(folder):
            path.parent.mkdir(exist_ok=True)
            write_map(path, read_map(folder))
        else:
            map_song(folder)
    return json.loads(path.read_text(encoding="utf-8"))


def pick(parts, index):
    if not isinstance(index, int) or not 0 <= index < len(parts):
        raise ValueError("Böyle bir satır ya da kelime yok.")
    return parts[index]


def make_handler(desk):
    class Handler(BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"

        def do_GET(self):
            self.answer(self.read)

        def do_POST(self):
            self.answer(self.write)

        def answer(self, action):
            try:
                if not self.is_ours():
                    self.close_connection = True
                    return self.send(403, {"error": "Bu ekran yalnız kendi penceresinden açılır."})
                action(urlsplit(self.path))
            except LookupError:
                self.send(404, {"error": "Bulunamadı."})
            except ValueError as error:
                self.close_connection = True
                self.send(400, {"error": str(error)})
            except (BrokenPipeError, ConnectionResetError, ConnectionAbortedError):
                self.close_connection = True
            except Exception as error:
                self.close_connection = True
                self.send(500, {"error": f"Beklenmeyen hata: {error!r}"})

        def is_ours(self):
            """Başka bir site tarayıcı üzerinden bu sunucuya istek atamasın."""
            home = [f"{host}:{self.server.server_port}" for host in ("127.0.0.1", "localhost")]
            if self.headers.get("Host") not in home:
                return False
            return self.command == "GET" or (self.headers.get("Origin") in [f"http://{host}" for host in home] and self.headers.get("X-Prova") == "1")

        def read(self, url):
            parts = [unquote(part) for part in url.path.strip("/").split("/")]
            if url.path == "/":
                return self.send(200, PAGE.read_bytes(), "text/html; charset=utf-8", {"Content-Security-Policy": RULES})
            if parts == ["songs"]:
                return self.send(200, desk.list_songs())
            if parts == ["progress"]:
                return self.send(200, desk.work)
            if len(parts) == 2 and parts[0] == "songs":
                return self.send(200, desk.show(parts[1]))
            if len(parts) == 3 and parts[0] == "songs" and parts[2] == "audio":
                return self.send(200, (desk.folder(parts[1]) / "audio.ogg").read_bytes(), "audio/ogg")
            if len(parts) == 3 and parts[0] == "songs" and parts[2] == "lrc":
                title, text = desk.lyrics_file(parts[1])
                return self.send(200, text.encode(), "text/plain; charset=utf-8", {"Content-Disposition": f"attachment; filename*=UTF-8''{quote(title or parts[1], safe='')}.lrc"})
            raise LookupError(url.path)

        def write(self, url):
            length = int(self.headers.get("Content-Length") or 0)
            if url.path == "/upload":
                return self.send(200, desk.keep_upload(parse_qs(url.query).get("name", [""])[0], self.rfile, length))
            if length > 1 << 20:
                raise ValueError("Söz metni çok uzun.")
            data = json.loads(self.rfile.read(length) or b"{}")
            parts = url.path.strip("/").split("/")
            title, artist = (str(data.get(name, "")).strip() for name in ("title", "artist"))
            if parts == ["lyrics"]:
                return self.send(200, desk.search(title, artist))
            if parts == ["songs"]:
                desk.start(str(data.get("lyrics", "")), data.get("language"), title, artist)
                return self.send(200, {})
            if len(parts) == 3 and parts[0] == "songs" and parts[2] == "check":
                return self.send(200, desk.check(parts[1], data.get("line"), float(data.get("by", 0)), data.get("word"), None if data.get("long") is None else float(data["long"])))
            if len(parts) == 3 and parts[0] == "songs" and parts[2] == "notes":
                return self.send(200, desk.check_notes(parts[1], data.get("phrase"), float(data.get("by", 0)), data.get("note"), data.get("silent")))
            if len(parts) == 3 and parts[0] == "songs" and parts[2] == "place":
                return self.send(200, desk.place(parts[1], data.get("line"), float(data["at"])))
            raise LookupError(url.path)

        def send(self, code, body, kind="application/json; charset=utf-8", extra=None):
            body = body if isinstance(body, bytes) else json.dumps(body, ensure_ascii=False).encode()
            self.send_response(code)
            for name, value in {"Content-Type": kind, "Content-Length": len(body), "Cache-Control": "no-store", "X-Content-Type-Options": "nosniff", **(extra or {})}.items():
                self.send_header(name, str(value))
            self.end_headers()
            self.wfile.write(body)

        def log_message(self, *_):
            pass

    return Handler


class Server(ThreadingHTTPServer):
    daemon_threads = True
    # Windows bu izinle iki ekranı aynı kapıda açar ve istekleri eskisine verir.
    allow_reuse_address = os.name != "nt"

    def handle_error(self, request, client_address):
        """Sekmesi kapanan tarayıcının yarım bıraktığı bağlantı hata sayılmaz."""
        if not isinstance(sys.exception(), ConnectionError):
            super().handle_error(request, client_address)


def open_screen(songs, port=0, show=True):
    """Ekranı yalnız bu bilgisayardan açılan bir adreste sunar; Ctrl+C ile kapanır."""
    songs.mkdir(parents=True, exist_ok=True)
    desk = Desk(songs.resolve())
    try:
        server = Server(("127.0.0.1", port), make_handler(desk))
    except OSError:
        desk.close()
        raise ValueError(f"{port} numaralı kapı dolu; ekran zaten açık olabilir") from None
    address = f"http://127.0.0.1:{server.server_port}/"
    print(f"ekran açık: {address}\nşarkılar: {desk.songs}\nkapatmak için Ctrl+C", flush=True)
    if show:
        webbrowser.open(address)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
        desk.close()
