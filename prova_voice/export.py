import hashlib
import io
import urllib.request
import warnings
import zipfile

import numpy as np
import onnx
import torch
from onnx import TensorProto, helper, numpy_helper

from .languages import LANGUAGES
from .letters import CHUNK, EDGE, load_model
from .notes.hearing import LEAST, ROUNDS, SPARSE, tone_shapes

OPSET = 17
SMALL = 2000
FRAMES = 1024
# Türkçe model 8 bitte sonucu değiştirmiyor; İngilizcesi kelime kaçırdığı için 16 bit kalır.
TIGHT = ("tr",)
LIBRARIES = (
    ("https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime.directml/1.24.4/microsoft.ml.onnxruntime.directml.1.24.4.nupkg", "e7eedec6a6f26dc39dc948276a75ef6d2bee3fff944d874ceed0bbd3b97bff40", "runtimes/win-x64/native/onnxruntime.dll"),
    ("https://api.nuget.org/v3-flatcontainer/microsoft.ai.directml/1.15.4/microsoft.ai.directml.1.15.4.nupkg", "9c9e6d822561c6c41b90e6994b3e8857cf1d66dbfb1e0c4c799c7c89b4e92da1", "bin/x64-win/DirectML.dll"),
)


class Letters(torch.nn.Module):
    """Harf modelinin olasılık günlüğü veren hâli."""

    def __init__(self, model):
        super().__init__()
        self.model = model

    def forward(self, sound):
        return torch.log_softmax(self.model(sound)[0], -1)


class Stem(torch.nn.Module):
    """Ses ayırma modelinin, Fourier dönüşümü dışarıda kalan ve tek sesi veren hâli."""

    def __init__(self, model, place):
        super().__init__()
        self.model, self.place = model, place

    def forward(self, mix, mag):
        kept = []
        self.model._spec = lambda sound: sound
        self.model._magnitude = lambda _: mag
        self.model._mask = lambda _, spec: kept.append(spec) or spec
        self.model._ispec = lambda *_: torch.zeros(1)
        wave = self.model(mix)
        return kept[0][:, self.place], wave[:, self.place]


def export_models(folder, tell=print):
    """Oyunun içinde çalışan motorun modellerini klasöre yazar: üç ses ayırma, dillerin harfleri ve perdeler."""
    from demucs.pretrained import get_model
    folder.mkdir(parents=True, exist_ok=True)
    # Dikkat katmanının hızlı yolu ONNX'e çevrilemiyor.
    torch.backends.mha.set_fastpath_enabled(False)
    bag = get_model("htdemucs_ft")
    for name in ("vocals", "drums", "bass"):
        tell(f"{name}.onnx yazılıyor")
        place = bag.sources.index(name)
        model = bag.models[place].eval()
        mix = torch.zeros(1, 2, int(model.segment * model.samplerate))
        mag = model._magnitude(model._spec(mix))
        write(Stem(model, place), (mix, mag), ("mix", "mag"), ("spec", "wave"), folder / f"{name}.onnx")
    for code, language in LANGUAGES.items():
        tell(f"{code}.onnx yazılıyor")
        write(Letters(load_model(language)[0]).eval(), (torch.zeros(1, CHUNK + 2 * EDGE),), ("sound",), ("letters",), folder / f"{code}.onnx", code in TIGHT)
    tell("pitches.onnx yazılıyor")
    onnx.save(pitch_model(), folder / "pitches.onnx")


def pitch_model():
    """Sesin tayfını hazır tını kalıplarına bölüştürüp her perdenin gücünü veren model (perde, kare)."""
    table, owners = tone_shapes()
    joined = np.array([owners == pitch for pitch in range(owners.max() + 1)], np.float32)
    values = {"table": table, "turned": table.T, "whole": table.sum(axis=0)[:, None] + SPARSE, "joined": joined, "least": LEAST}
    weights = [numpy_helper.from_array(np.ascontiguousarray(value, np.float32), name) for name, value in values.items()]
    nodes = [helper.make_node("MatMul", ["turned", "seen"], ["first"]), helper.make_node("Max", ["first", "least"], ["power0"])]
    for step in range(ROUNDS):
        nodes += [helper.make_node("MatMul", ["table", f"power{step}"], [f"made{step}"]), helper.make_node("Add", [f"made{step}", "least"], [f"sum{step}"]),
                  helper.make_node("Div", ["seen", f"sum{step}"], [f"ratio{step}"]), helper.make_node("MatMul", ["turned", f"ratio{step}"], [f"back{step}"]),
                  helper.make_node("Div", [f"back{step}", "whole"], [f"turn{step}"]), helper.make_node("Mul", [f"power{step}", f"turn{step}"], [f"power{step + 1}"])]
    nodes.append(helper.make_node("MatMul", ["joined", f"power{ROUNDS}"], ["power"]))
    shaped = lambda name, rows: helper.make_tensor_value_info(name, TensorProto.FLOAT, [rows, FRAMES])
    graph = helper.make_graph(nodes, "pitches", [shaped("seen", len(table))], [shaped("power", len(joined))], weights)
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", OPSET)], ir_version=8)
    onnx.checker.check_model(model)
    return model


def write(model, inputs, names, outputs, path, tight=False):
    room = io.BytesIO()
    with warnings.catch_warnings(), torch.no_grad():
        warnings.simplefilter("ignore")
        torch.onnx.export(model, inputs, room, input_names=list(names), output_names=list(outputs), opset_version=OPSET, dynamo=False)
    onnx.save(shrink(onnx.load_model_from_string(room.getvalue()), tight), path)


def shrink(model, tight):
    """Ağırlıkları 16 bit, istenirse çarpım matrislerini 8 bit saklar; hesap yine tam duyarlıkta yapılır."""
    graph = model.graph
    matrices = {name for node in graph.node if node.op_type == "MatMul" for name in node.input}
    kept, opening = [], []
    for weight in graph.initializer:
        name = weight.name
        if weight.data_type != TensorProto.FLOAT or np.prod(weight.dims) < SMALL:
            kept.append(weight)
            continue
        values = numpy_helper.to_array(weight)
        if tight and name in matrices and values.ndim == 2:
            scale = np.maximum(np.abs(values).max(axis=0), 1e-9) / 127
            kept += [numpy_helper.from_array(np.clip(np.rint(values / scale), -127, 127).astype(np.int8), name + "_q"),
                     numpy_helper.from_array(scale.astype(np.float32), name + "_s"), numpy_helper.from_array(np.zeros(len(scale), np.int8), name + "_z")]
            opening.append(helper.make_node("DequantizeLinear", [name + "_q", name + "_s", name + "_z"], [name], axis=1))
        else:
            kept.append(numpy_helper.from_array(values.astype(np.float16), name + "_h"))
            opening.append(helper.make_node("Cast", [name + "_h"], [name], to=TensorProto.FLOAT))
    nodes = opening + list(graph.node)
    del graph.initializer[:], graph.node[:]
    graph.initializer.extend(kept)
    graph.node.extend(nodes)
    return model


def fetch_libraries(folder, tell=print):
    """Modelleri çalıştıran Windows kitaplıklarını NuGet'ten indirir; dosya beklenenle aynı değilse durur."""
    folder.mkdir(parents=True, exist_ok=True)
    for address, digest, member in LIBRARIES:
        target = folder / member.rsplit("/", 1)[1]
        if target.exists() and hashlib.sha256(target.read_bytes()).hexdigest() == digest:
            continue
        tell(f"{target.name} indiriliyor")
        with urllib.request.urlopen(address, timeout=120) as answer:
            library = zipfile.ZipFile(io.BytesIO(answer.read())).read(member)
        if hashlib.sha256(library).hexdigest() != digest:
            raise ValueError(f"{target.name} beklenen dosya değil, yazılmadı")
        target.write_bytes(library)
