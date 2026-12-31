import hashlib
import io
import shutil
import urllib.request
import zipfile
from pathlib import Path

import numpy as np
import onnx
import torch
from onnx import TensorProto, helper, numpy_helper

from .fission import as_bytes, export_separation, trace
from .languages import LANGUAGES
from .letters import CHUNK, EDGE, load_model
from .notes.hearing import LEAST, ROUNDS, SPARSE, tone_shapes

OPSET = 17
LICENSES = Path(__file__).parents[1] / "unity/com.baybaris.prova-voice-maker/Licenses"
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


def export_models(folder, fission=None, tell=print):
    """Oyunun içinde çalışan motorun modellerini klasöre yazar: ses ayırmanın iki parçası, dillerin harfleri ve perdeler.

    fission, Stem Fission'ın kodunu ve ağırlıklarını taşıyan klasördür; verilmezse klasörde duran ses ayırma modelleri kalır.
    """
    absent = [name for name in ("hear.onnx", "split.onnx") if not (folder / name).exists()]
    if absent and not fission:
        raise ValueError(f"{' ve '.join(absent)} yok: Stem Fission'ın stem_fission paketini ve v1-Small ağırlıklarını bir klasöre koyup --fission ile ver")
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "licenses").mkdir(exist_ok=True)
    for text in LICENSES.glob("*.txt"):
        shutil.copyfile(text, folder / "licenses" / text.name)
    # Dikkat katmanının hızlı yolu ONNX'e çevrilemiyor.
    torch.backends.mha.set_fastpath_enabled(False)
    if fission:
        export_separation(fission, folder, OPSET, tell)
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
    with torch.no_grad():
        onnx.save(shrink(trace(model, inputs, list(names), list(outputs), OPSET), tight), path)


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
            weights, node = as_bytes(values, name, name)
            kept += weights
            opening.append(node)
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
