"""Ses ayırma modeli Stem Fission Small'u, oyunun içinde çalışan iki parçaya çevirir."""
import io
import sys
import warnings
from types import MethodType

import numpy as np
import onnx
import torch
import torch.nn.functional as F
from onnx import TensorProto, helper, numpy_helper

MODEL = "v1-Small"
FRAMES, MEL_FRAMES, MELS, BINS = 801, 800, 128, 1025
SMALL = 20000
# Tam boy hesaplanan katlar ve her birinin kaç dilimde döneceği.
TIME_TURNS = (16, 8, 4, 2, 2, 4, 8, 16)
BAND_TURNS = {0: 9, 1: 8, 2: 3, 5: 3, 6: 8, 7: 9}
EDGE_TURNS = 9


def export_separation(source, folder, opset, tell=print):
    """Şarkıyı dinleyen hear.onnx ile seslerin maskesini çıkaran split.onnx dosyalarını yazar.

    source, Stem Fission'ın stem_fission paketini ve ağırlıklarını taşıyan klasördür.
    """
    encoder, separator = load(source)
    device = next(separator.parameters()).device
    mel, spectrum = torch.randn(1, MEL_FRAMES, MELS, device=device), torch.randn(1, 4, FRAMES, BINS, device=device)
    hear, split = Hear(encoder, separator).eval(), Split(separator).eval()
    with torch.no_grad():
        residuals = hear(mel)
        names = [f"r{place}" for place in range(len(residuals))]
        tell("hear.onnx yazılıyor")
        onnx.save(tighten(trace(hear, (mel,), ["mel"], names, opset)), folder / "hear.onnx")
        tell("split.onnx yazılıyor")
        bodies = take_out_loops(separator, split, spectrum, residuals)
        model = trace(split, (spectrum, *residuals), ["spectrum", *names], ["masks"], opset)
        put_back_loops(model, [trace(body, (piece,), ["piece"], ["made"], opset).graph for body, piece, _ in bodies], [turns for *_, turns in bodies])
        onnx.save(model, folder / "split.onnx")


def load(source):
    """Ağırlıkları yarım duyarlıkta açar ve ONNX'e çevrilemeyen işlemlerin yerine eşdeğerlerini koyar."""
    if not (source / "stem_fission").is_dir():
        raise FileNotFoundError(2, "", str(source / "stem_fission"))
    sys.path.insert(0, str(source.resolve()))
    from stem_fission import encoder as listening, separator as splitting
    from stem_fission.models import MODELS, load_pretrained
    spec = MODELS[MODEL]
    ((_, separator_weights),) = spec.separator_weights.items()
    for name in (spec.encoder_weights, separator_weights):
        if not (source / name).is_file():
            raise FileNotFoundError(2, "", str(source / name))

    turns = 10000 ** (-torch.arange(0, splitting.HEAD_DIM, 2) / splitting.HEAD_DIM)
    listening.rotary_embedding, listening.apply_rotary, splitting.apply_rotary = rotary, turn, turn
    # Boylar sabit olduğu için döndürme açıları modele sayı olarak yazılır.
    splitting._rotary = lambda length, device: rotary(torch.outer(torch.arange(int(length)).float(), turns)).to(device)
    splitting._add_residual = lambda x, residual: x + residual

    device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
    ready = {"device": device, "dtype": torch.float16, "weights_dir": source}
    encoder = load_pretrained(listening.AudioEncoder, spec.encoder, spec.encoder_weights, **ready)
    separator = load_pretrained(splitting.Separator, spec.separator, separator_weights, **ready)
    spread = encoder._rotary
    encoder._rotary = lambda steps, device: spread(int(steps), torch.device("cpu")).to(device)
    for module in separator.modules():
        if isinstance(module, torch.nn.RMSNorm):
            module.forward = MethodType(even_out, module)
    return encoder, separator


def rotary(angles):
    return torch.stack((angles.cos(), angles.sin()), -1)


def turn(x, rotary):
    a, b = x.float().unflatten(-1, (-1, 2)).unbind(-1)
    cos, sin = rotary.unbind(-1)
    return torch.stack((a * cos - b * sin, a * sin + b * cos), -1).flatten(-2).to(x.dtype)


def even_out(self, x):
    wide = x.float()
    return (wide / (wide.square().mean(-1, keepdim=True) + (self.eps or 1e-24)).sqrt()).to(x.dtype) * self.weight


class Hear(torch.nn.Module):
    """Sesin mel tablosundan, ayırıcının her katına eklenecek değerleri çıkarır."""

    def __init__(self, encoder, separator):
        super().__init__()
        self.encoder, self.adapters, self.strides = encoder, separator.adapters, (1, *separator.config.strides)
        last = MEL_FRAMES // 4 - 1
        # Dinleyicinin adımları 40, ayırıcının kareleri 10 ms'dir; ara değerler iki komşu adımdan gelir.
        place = ((torch.arange(MEL_FRAMES) * 0.01 * 24000 - (960 - 1) / 2) / 960).clamp(0, last)
        self.left, self.right, self.weight = place.long(), (place.long() + 1).clamp(max=last), (place - place.long())[:, None, None]

    def forward(self, mel):
        kind, device = self.encoder.norm.weight.dtype, mel.device
        steps = self.encoder._encode(mel.to(kind))
        before, after = steps.index_select(1, self.left.to(device)), steps.index_select(1, self.right.to(device))
        features = F.layer_norm(before + (after - before) * self.weight.to(device, kind), (steps.shape[-1],))
        return tuple(self.fill(adapter(features[:, ::stride]), stride) for adapter, stride in zip(self.adapters, self.strides))

    @staticmethod
    def fill(residual, stride):
        """Dinleyicinin duymadığı son kareyi sıfırla tamamlar."""
        spare = (FRAMES + stride - 1) // stride - len(range(0, MEL_FRAMES, stride))
        return F.pad(residual, (0, 0, 0, 0, 0, spare)).float()


class Split(torch.nn.Module):
    """Tayftan ve dinleyicinin duyduklarından dört sesin maskesini çıkarır."""

    def __init__(self, separator):
        super().__init__()
        self.separator = separator

    def forward(self, spectrum, *residuals):
        kind = self.separator.decoder.conv_out.weight.dtype
        return self.separator._transform(spectrum.to(kind), [residual.to(kind) for residual in residuals], None).float()


class Hole(torch.autograd.Function):
    """Döngünün dosyadaki yerini tutar."""

    @staticmethod
    def forward(ctx, x, which, *shape):
        return x.new_zeros(shape)

    @staticmethod
    def symbolic(graph, x, which, *shape):
        return graph.op("prova::Turns", x, which_i=which).setType(x.type().with_sizes(shape))


class Turning(torch.nn.Module):
    """Dilim dilim hesaplanacak katın yerine geçer; spare, dilimler eşit olsun diye eklenen boş sıradır."""

    def __init__(self, which, shape, spare, batched):
        super().__init__()
        self.which, self.shape, self.spare, self.batched = which, shape, spare, batched

    def forward(self, x, *_):
        x = x[0] if self.batched else x
        if self.spare:
            made = Hole.apply(F.pad(x, (0, 0, 0, 0, 0, self.spare)), self.which, *self.shape)[:-self.spare]
        else:
            made = Hole.apply(x, self.which, *self.shape)
        return made[None] if self.batched else made


class Body(torch.nn.Module):
    def __init__(self, run, *modules):
        super().__init__()
        self.held, self.run = torch.nn.ModuleList(modules), run

    def forward(self, piece):
        return self.run(piece)


def take_out_loops(separator, split, spectrum, residuals):
    """Tam boy hesaplanan katları çıkarıp yerlerine boşluk koyar; gövdelerini, örnek girdilerini ve kaç kez döneceklerini verir.

    DirectML her düğüm için ayrı yer tuttuğundan dilimler ayrı düğümler olsa bellek kazanılmaz; tek gövdeli döngü kazandırır.
    """
    layers, encoder, decoder = separator.layers, separator.encoder, separator.decoder
    axes = [(getattr(layers[place], part), layers[place], part, count) for part, turns in (("time", enumerate(TIME_TURNS)), ("band", BAND_TURNS.items())) for place, count in turns]
    seen = {}
    hooks = [module.register_forward_pre_hook(lambda module, inputs: seen.setdefault(module, inputs) and None) for module in (*(axis[0] for axis in axes), encoder.norm_in, decoder.attention)]
    split(spectrum, *residuals)
    for hook in hooks:
        hook.remove()
    bodies = []

    def turning(run, x, count, batched, *modules):
        step = -(-len(x) // count)
        body, piece = Body(run, *modules).eval(), x[:step].clone()
        bodies.append((body, piece, count))
        return Turning(len(bodies) - 1, (step * count, *body(piece).shape[1:]), step * count - len(x), batched)

    for module, layer, part, count in axes:
        x, angles = seen[module]
        setattr(layer, part, turning(lambda piece, module=module, angles=angles: module(piece, angles), x, count, False, module))
    first, norm, last = encoder.attention, encoder.norm_in, decoder.attention
    encoder.attention = turning(lambda piece: first(norm(piece)[None])[0], seen[norm][0][0], EDGE_TURNS, True, first, norm)
    encoder.norm_in = torch.nn.Identity()
    decoder.attention = turning(lambda piece: last(piece[None])[0], seen[last][0][0], EDGE_TURNS, True, last)
    return bodies


def put_back_loops(model, graphs, turns):
    """Boşluklara, gövdesi ayrı çevrilmiş Loop düğümlerini koyar."""
    nodes = []
    for node in model.graph.node:
        if node.op_type != "Turns":
            nodes.append(node)
            continue
        which = node.attribute[0].i
        nodes += loop(model.graph, graphs[which], turns[which], f"t{which}_", node.input[0], node.output[0])
    del model.graph.node[:]
    model.graph.node.extend(nodes)
    kept = [each for each in model.opset_import if each.domain != "prova"]
    del model.opset_import[:]
    model.opset_import.extend(kept)
    onnx.checker.check_model(model)


def loop(outer, body, count, mark, source, target):
    def named(name):
        return mark + name if name else name

    for node in body.node:
        node.name = named(node.name)
        node.input[:], node.output[:] = [named(name) for name in node.input], [named(name) for name in node.output]
    for each in (*body.initializer, *body.input, *body.output):
        each.name = named(each.name)
    step, *rest = (side.dim_value for side in body.output[0].type.tensor_type.shape.dim)
    whole = lambda name, value: numpy_helper.from_array(np.array(value, np.int64), named(name))
    slicing = [helper.make_node("Reshape", [named("i"), named("one")], [named("i1")]),
               helper.make_node("Mul", [named("i1"), named("step")], [named("from")]),
               helper.make_node("Add", [named("from"), named("step")], [named("to")]),
               helper.make_node("Slice", [source, named("from"), named("to"), named("zero")], [named("piece")]),
               helper.make_node("Identity", [named("go")], [named("on")])]
    inner = helper.make_graph(slicing + list(body.node), named("body"),
                              [helper.make_tensor_value_info(named("i"), TensorProto.INT64, []), helper.make_tensor_value_info(named("go"), TensorProto.BOOL, [])],
                              [helper.make_tensor_value_info(named("on"), TensorProto.BOOL, []), body.output[0]],
                              [*body.initializer, whole("step", [step]), whole("one", [1]), whole("zero", [0])])
    outer.initializer.extend([whole("count", count), numpy_helper.from_array(np.array(True), named("start")), whole("whole", [count * step, *rest])])
    return [helper.make_node("Loop", [named("count"), named("start")], [named("stack")], body=inner, name=named("loop")),
            helper.make_node("Reshape", [named("stack"), named("whole")], [target])]


def tighten(model):
    """Çarpım matrislerini 8 bit saklar; hesap yarım duyarlıkta kalır."""
    graph = model.graph
    matrices = {node.input[1] for node in graph.node if node.op_type == "MatMul"}
    kept, opening = [], []
    for weight in graph.initializer:
        if weight.name not in matrices or len(weight.dims) != 2 or np.prod(weight.dims) <= SMALL:
            kept.append(weight)
            continue
        weights, node = as_bytes(numpy_helper.to_array(weight).astype(np.float32), weight.name, weight.name + "_f")
        kept += weights
        opening += [node, helper.make_node("Cast", [weight.name + "_f"], [weight.name], to=TensorProto.FLOAT16)]
    nodes = opening + list(graph.node)
    del graph.node[:], graph.initializer[:]
    graph.node.extend(nodes)
    graph.initializer.extend(kept)
    return model


def as_bytes(values, name, output):
    """Matrisi sütun sütun ölçeklenmiş 8 bite indirir; ağırlıkları ve onu açan düğümü verir."""
    scale = np.maximum(np.abs(values).max(axis=0), 1e-9) / 127
    weights = {"_q": np.clip(np.rint(values / scale), -127, 127).astype(np.int8), "_s": scale.astype(np.float32), "_z": np.zeros(len(scale), np.int8)}
    return [numpy_helper.from_array(value, name + end) for end, value in weights.items()], helper.make_node("DequantizeLinear", [name + end for end in weights], [output], axis=1)


def trace(model, inputs, names, outputs, opset):
    room = io.BytesIO()
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        torch.onnx.export(model, inputs, room, input_names=names, output_names=outputs, opset_version=opset, dynamo=False)
    return onnx.load_model_from_string(room.getvalue())
