"""One template for the structural f32/f64 kernels and the f64 math kernels.

Regenerate dsp_extra.ptx and dsp_bf16.ptx from this file. The package embeds those
images; the driver JITs them. Edit this script, then run it, instead of copying kernels.
"""

from pathlib import Path
import re
from linear_ptx import (
    CHOL_PANEL,
    CHOL_SOLVE,
    DIAG_ADD,
    GEMM,
    LU_PANEL,
    LU_SOLVE,
    MAX_ABS,
    PACK,
    SUB_BLOCK,
)
from spectra_kernels import spectra_features

ROOT = Path(__file__).resolve().parent
SOURCE = (ROOT / "dsp.ptx").read_text(encoding="utf-8")

HEX = {
    "0f00000000": "0d0000000000000000",
    "0fFF800000": "0dFFF0000000000000",
    "0f80000000": "0d8000000000000000",
    "0f40000000": "0d4000000000000000",
    "0f3F000000": "0d3FE0000000000000",
    "0f3F800000": "0d3FF0000000000000",
    "0f0DA24260": "0d39B4484BFEEBC2A0",
}


def extract(name: str) -> str:
    marker = f".visible .entry {name}("
    start = SOURCE.index(marker)
    nxt = SOURCE.find("\n.visible .entry ", start + 1)
    body = SOURCE[start:] if nxt < 0 else SOURCE[start:nxt]
    return body.rstrip() + "\n"


def widen(body: str, old: str, new: str) -> str:
    body = body.replace(f".visible .entry {old}(", f".visible .entry {new}(")
    body = body.replace(".f32", ".f64")
    body = re.sub(r"(mul\.wide\.u32 %off, %\w+, )4", r"\g<1>8", body)
    body = body.replace("atom.global.add.f64", "atom.global.add.f64")
    for src, dst in HEX.items():
        body = body.replace(src, dst)
    leftover = set(re.findall(r"0f[0-9A-Fa-f]+", body))
    if leftover:
        raise SystemExit(f"{new} still has float hex {leftover}")
    return body


def stockham(ty: str, sz: int, name: str) -> str:
    return f"""
.visible .entry {name}(
    .param .u64 re,
    .param .u64 im,
    .param .u64 twr,
    .param .u64 twi,
    .param .u32 length,
    .param .u32 stride,
    .param .u32 span,
    .param .u32 innerPitch,
    .param .u32 group)
{{
    .reg .pred %p, %odd, %active, %a0, %a1;
    .reg .b32 %tx, %bdx, %bx, %n, %stride, %span, %pitch, %group;
    .reg .b32 %item, %inner, %base, %i, %len, %q, %k, %g, %step, %idx, %idx2, %idx3;
    .reg .b32 %o, %o1, %o2, %o3, %n4, %n2, %n34, %half, %log, %bit, %t2, %i1, %i2, %i3;
    .reg .b32 %elem, %bytes;
    .reg .b64 %re, %im, %twr, %twi, %addr, %off, %sbase;
    .reg .{ty} %ar, %ai, %br, %bi, %cr, %ci, %dr, %di;
    .reg .{ty} %w1r, %w1i, %w2r, %w2i, %w3r, %w3i;
    .reg .{ty} %Br, %Bi, %Cr, %Ci, %Dr, %Di, %tmp, %tr, %ti;
    .reg .{ty} %ur, %ui, %vr, %vi, %wr, %wi;
    .reg .{ty} %ur1, %ui1, %tr1, %ti1;

    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u64 %twr, [twr];
    ld.param.u64 %twi, [twi];
    ld.param.u32 %n, [length];
    ld.param.u32 %stride, [stride];
    ld.param.u32 %span, [span];
    ld.param.u32 %pitch, [innerPitch];
    ld.param.u32 %group, [group];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    div.u32 %item, %bx, %group;
    rem.u32 %inner, %bx, %group;
    mul.lo.u32 %base, %item, %span;
    mad.lo.u32 %base, %inner, %pitch, %base;
    cvta.shared.u64 %sbase, dynsmem;
    mov.u32 %bytes, {sz};

    mov.u32 %i, %tx;
load:
    setp.ge.u32 %p, %i, %n;
    @%p bra loaded;
    mul.lo.u32 %elem, %i, %stride;
    add.u32 %elem, %elem, %base;
    mul.wide.u32 %off, %elem, %bytes;
    add.u64 %addr, %re, %off;
    ld.global.{ty} %ar, [%addr];
    add.u64 %addr, %im, %off;
    ld.global.{ty} %ai, [%addr];
    mul.wide.u32 %off, %i, %bytes;
    add.u64 %addr, %sbase, %off;
    st.shared.{ty} [%addr], %ar;
    add.u32 %elem, %n, %i;
    mul.wide.u32 %off, %elem, %bytes;
    add.u64 %addr, %sbase, %off;
    st.shared.{ty} [%addr], %ai;
    add.u32 %i, %i, %bdx;
    bra load;
loaded:
    bar.sync 0;

    mov.u32 %log, 0;
    mov.u32 %i, %n;
logloop:
    setp.le.u32 %p, %i, 1;
    @%p bra logdone;
    shr.u32 %i, %i, 1;
    add.u32 %log, %log, 1;
    bra logloop;
logdone:
    and.b32 %bit, %log, 1;
    setp.ne.u32 %odd, %bit, 0;
    mov.u32 %len, 4;
    @%odd bra odd4;

even4:
    setp.gt.u32 %p, %len, %n;
    @%p bra store;
    {radix4(ty)}
    shl.b32 %len, %len, 2;
    bra even4;

odd4:
    shl.b32 %i, %len, 1;
    setp.gt.u32 %p, %i, %n;
    @%p bra radix2;
    {radix4(ty)}
    shl.b32 %len, %len, 2;
    bra odd4;

radix2:
    {radix2(ty)}

store:
    mov.u32 %i, %tx;
storeloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra stored;
    mul.wide.u32 %off, %i, %bytes;
    add.u64 %addr, %sbase, %off;
    ld.shared.{ty} %ar, [%addr];
    add.u32 %elem, %n, %i;
    mul.wide.u32 %off, %elem, %bytes;
    add.u64 %addr, %sbase, %off;
    ld.shared.{ty} %ai, [%addr];
    mul.lo.u32 %elem, %i, %stride;
    add.u32 %elem, %elem, %base;
    mul.wide.u32 %off, %elem, %bytes;
    add.u64 %addr, %re, %off;
    st.global.{ty} [%addr], %ar;
    add.u64 %addr, %im, %off;
    st.global.{ty} [%addr], %ai;
    add.u32 %i, %i, %bdx;
    bra storeloop;
stored:
    ret;
}}
"""


def radix4(ty: str) -> str:
    return f"""
    shr.u32 %q, %len, 2;
    shr.u32 %n4, %n, 2;
    shr.u32 %n2, %n, 1;
    add.u32 %n34, %n2, %n4;
    setp.lt.u32 %active, %tx, %n4;
    div.u32 %g, %tx, %q;
    rem.u32 %k, %tx, %q;
    div.u32 %step, %n, %len;
    mul.lo.u32 %idx, %k, %step;
    shl.b32 %idx2, %idx, 1;
    add.u32 %idx3, %idx2, %idx;
    mul.lo.u32 %o, %g, %len;
    add.u32 %o, %o, %k;
    add.u32 %o1, %o, %q;
    add.u32 %o2, %o1, %q;
    add.u32 %o3, %o2, %q;
    @%active mul.wide.u32 %off, %idx, %bytes;
    @%active add.u64 %addr, %twr, %off;
    @%active ld.global.{ty} %w1r, [%addr];
    @%active add.u64 %addr, %twi, %off;
    @%active ld.global.{ty} %w1i, [%addr];
    @%active mul.wide.u32 %off, %idx2, %bytes;
    @%active add.u64 %addr, %twr, %off;
    @%active ld.global.{ty} %w2r, [%addr];
    @%active add.u64 %addr, %twi, %off;
    @%active ld.global.{ty} %w2i, [%addr];
    @%active mul.wide.u32 %off, %idx3, %bytes;
    @%active add.u64 %addr, %twr, %off;
    @%active ld.global.{ty} %w3r, [%addr];
    @%active add.u64 %addr, %twi, %off;
    @%active ld.global.{ty} %w3i, [%addr];
    @%active mul.wide.u32 %off, %tx, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active ld.shared.{ty} %ar, [%addr];
    @%active add.u32 %elem, %n, %tx;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active ld.shared.{ty} %ai, [%addr];
    @%active add.u32 %elem, %tx, %n4;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active ld.shared.{ty} %br, [%addr];
    @%active add.u32 %elem, %elem, %n;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active ld.shared.{ty} %bi, [%addr];
    @%active add.u32 %elem, %tx, %n2;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active ld.shared.{ty} %cr, [%addr];
    @%active add.u32 %elem, %elem, %n;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active ld.shared.{ty} %ci, [%addr];
    @%active add.u32 %elem, %tx, %n34;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active ld.shared.{ty} %dr, [%addr];
    @%active add.u32 %elem, %elem, %n;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active ld.shared.{ty} %di, [%addr];
    bar.sync 0;
    @%active mul.{ty} %tr, %br, %w1r;
    @%active mul.{ty} %tmp, %bi, %w1i;
    @%active sub.{ty} %Br, %tr, %tmp;
    @%active mul.{ty} %ti, %br, %w1i;
    @%active mul.{ty} %tmp, %bi, %w1r;
    @%active add.{ty} %Bi, %ti, %tmp;
    @%active mul.{ty} %tr, %cr, %w2r;
    @%active mul.{ty} %tmp, %ci, %w2i;
    @%active sub.{ty} %Cr, %tr, %tmp;
    @%active mul.{ty} %ti, %cr, %w2i;
    @%active mul.{ty} %tmp, %ci, %w2r;
    @%active add.{ty} %Ci, %ti, %tmp;
    @%active mul.{ty} %tr, %dr, %w3r;
    @%active mul.{ty} %tmp, %di, %w3i;
    @%active sub.{ty} %Dr, %tr, %tmp;
    @%active mul.{ty} %ti, %dr, %w3i;
    @%active mul.{ty} %tmp, %di, %w3r;
    @%active add.{ty} %Di, %ti, %tmp;
    @%active add.{ty} %tr, %ar, %Br;
    @%active add.{ty} %tr, %tr, %Cr;
    @%active add.{ty} %ur, %tr, %Dr;
    @%active add.{ty} %ti, %ai, %Bi;
    @%active add.{ty} %ti, %ti, %Ci;
    @%active add.{ty} %ui, %ti, %Di;
    @%active mul.wide.u32 %off, %o, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active st.shared.{ty} [%addr], %ur;
    @%active add.u32 %elem, %n, %o;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active st.shared.{ty} [%addr], %ui;
    @%active add.{ty} %tr, %ar, %Bi;
    @%active sub.{ty} %tr, %tr, %Cr;
    @%active sub.{ty} %ur, %tr, %Di;
    @%active sub.{ty} %ti, %ai, %Br;
    @%active sub.{ty} %ti, %ti, %Ci;
    @%active add.{ty} %ui, %ti, %Dr;
    @%active mul.wide.u32 %off, %o1, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active st.shared.{ty} [%addr], %ur;
    @%active add.u32 %elem, %n, %o1;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active st.shared.{ty} [%addr], %ui;
    @%active sub.{ty} %tr, %ar, %Br;
    @%active add.{ty} %tr, %tr, %Cr;
    @%active sub.{ty} %ur, %tr, %Dr;
    @%active sub.{ty} %ti, %ai, %Bi;
    @%active add.{ty} %ti, %ti, %Ci;
    @%active sub.{ty} %ui, %ti, %Di;
    @%active mul.wide.u32 %off, %o2, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active st.shared.{ty} [%addr], %ur;
    @%active add.u32 %elem, %n, %o2;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active st.shared.{ty} [%addr], %ui;
    @%active sub.{ty} %tr, %ar, %Bi;
    @%active sub.{ty} %tr, %tr, %Cr;
    @%active add.{ty} %ur, %tr, %Di;
    @%active add.{ty} %ti, %ai, %Br;
    @%active sub.{ty} %ti, %ti, %Ci;
    @%active sub.{ty} %ui, %ti, %Dr;
    @%active mul.wide.u32 %off, %o3, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active st.shared.{ty} [%addr], %ur;
    @%active add.u32 %elem, %n, %o3;
    @%active mul.wide.u32 %off, %elem, %bytes;
    @%active add.u64 %addr, %sbase, %off;
    @%active st.shared.{ty} [%addr], %ui;
    bar.sync 0;
"""


def radix2(ty: str) -> str:
    return f"""
    shr.u32 %half, %n, 1;
    setp.lt.u32 %a0, %tx, %half;
    add.u32 %t2, %tx, %bdx;
    setp.lt.u32 %a1, %t2, %half;
    @%a0 mul.wide.u32 %off, %tx, %bytes;
    @%a0 add.u64 %addr, %twr, %off;
    @%a0 ld.global.{ty} %wr, [%addr];
    @%a0 add.u64 %addr, %twi, %off;
    @%a0 ld.global.{ty} %wi, [%addr];
    @%a0 mul.wide.u32 %off, %tx, %bytes;
    @%a0 add.u64 %addr, %sbase, %off;
    @%a0 ld.shared.{ty} %ur, [%addr];
    @%a0 add.u32 %elem, %n, %tx;
    @%a0 mul.wide.u32 %off, %elem, %bytes;
    @%a0 add.u64 %addr, %sbase, %off;
    @%a0 ld.shared.{ty} %ui, [%addr];
    @%a0 add.u32 %elem, %tx, %half;
    @%a0 mul.wide.u32 %off, %elem, %bytes;
    @%a0 add.u64 %addr, %sbase, %off;
    @%a0 ld.shared.{ty} %vr, [%addr];
    @%a0 add.u32 %elem, %elem, %n;
    @%a0 mul.wide.u32 %off, %elem, %bytes;
    @%a0 add.u64 %addr, %sbase, %off;
    @%a0 ld.shared.{ty} %vi, [%addr];
    @%a0 mul.{ty} %tr, %vr, %wr;
    @%a0 mul.{ty} %tmp, %vi, %wi;
    @%a0 sub.{ty} %tr, %tr, %tmp;
    @%a0 mul.{ty} %ti, %vr, %wi;
    @%a0 mul.{ty} %tmp, %vi, %wr;
    @%a0 add.{ty} %ti, %ti, %tmp;
    @%a1 mul.wide.u32 %off, %t2, %bytes;
    @%a1 add.u64 %addr, %twr, %off;
    @%a1 ld.global.{ty} %w1r, [%addr];
    @%a1 add.u64 %addr, %twi, %off;
    @%a1 ld.global.{ty} %w1i, [%addr];
    @%a1 mul.wide.u32 %off, %t2, %bytes;
    @%a1 add.u64 %addr, %sbase, %off;
    @%a1 ld.shared.{ty} %ur1, [%addr];
    @%a1 add.u32 %elem, %n, %t2;
    @%a1 mul.wide.u32 %off, %elem, %bytes;
    @%a1 add.u64 %addr, %sbase, %off;
    @%a1 ld.shared.{ty} %ui1, [%addr];
    @%a1 add.u32 %elem, %t2, %half;
    @%a1 mul.wide.u32 %off, %elem, %bytes;
    @%a1 add.u64 %addr, %sbase, %off;
    @%a1 ld.shared.{ty} %br, [%addr];
    @%a1 add.u32 %elem, %elem, %n;
    @%a1 mul.wide.u32 %off, %elem, %bytes;
    @%a1 add.u64 %addr, %sbase, %off;
    @%a1 ld.shared.{ty} %bi, [%addr];
    @%a1 mul.{ty} %tr1, %br, %w1r;
    @%a1 mul.{ty} %tmp, %bi, %w1i;
    @%a1 sub.{ty} %tr1, %tr1, %tmp;
    @%a1 mul.{ty} %ti1, %br, %w1i;
    @%a1 mul.{ty} %tmp, %bi, %w1r;
    @%a1 add.{ty} %ti1, %ti1, %tmp;
    bar.sync 0;
    @%a0 add.{ty} %Br, %ur, %tr;
    @%a0 add.{ty} %Bi, %ui, %ti;
    @%a0 sub.{ty} %Cr, %ur, %tr;
    @%a0 sub.{ty} %Ci, %ui, %ti;
    @%a0 mul.wide.u32 %off, %tx, %bytes;
    @%a0 add.u64 %addr, %sbase, %off;
    @%a0 st.shared.{ty} [%addr], %Br;
    @%a0 add.u32 %elem, %n, %tx;
    @%a0 mul.wide.u32 %off, %elem, %bytes;
    @%a0 add.u64 %addr, %sbase, %off;
    @%a0 st.shared.{ty} [%addr], %Bi;
    @%a0 add.u32 %elem, %tx, %half;
    @%a0 mul.wide.u32 %off, %elem, %bytes;
    @%a0 add.u64 %addr, %sbase, %off;
    @%a0 st.shared.{ty} [%addr], %Cr;
    @%a0 add.u32 %elem, %elem, %n;
    @%a0 mul.wide.u32 %off, %elem, %bytes;
    @%a0 add.u64 %addr, %sbase, %off;
    @%a0 st.shared.{ty} [%addr], %Ci;
    @%a1 add.{ty} %Dr, %ur1, %tr1;
    @%a1 add.{ty} %Di, %ui1, %ti1;
    @%a1 sub.{ty} %w2r, %ur1, %tr1;
    @%a1 sub.{ty} %w2i, %ui1, %ti1;
    @%a1 mul.wide.u32 %off, %t2, %bytes;
    @%a1 add.u64 %addr, %sbase, %off;
    @%a1 st.shared.{ty} [%addr], %Dr;
    @%a1 add.u32 %elem, %n, %t2;
    @%a1 mul.wide.u32 %off, %elem, %bytes;
    @%a1 add.u64 %addr, %sbase, %off;
    @%a1 st.shared.{ty} [%addr], %Di;
    @%a1 add.u32 %elem, %t2, %half;
    @%a1 mul.wide.u32 %off, %elem, %bytes;
    @%a1 add.u64 %addr, %sbase, %off;
    @%a1 st.shared.{ty} [%addr], %w2r;
    @%a1 add.u32 %elem, %elem, %n;
    @%a1 mul.wide.u32 %off, %elem, %bytes;
    @%a1 add.u64 %addr, %sbase, %off;
    @%a1 st.shared.{ty} [%addr], %w2i;
    bar.sync 0;
"""


def map_kernel(name: str, ty: str, sz: int, op: str) -> str:
    return f"""
.visible .entry {name}(
    .param .u64 src,
    .param .u64 dst,
    .param .u32 n)
{{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .{ty} %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, {sz};
    add.u64 %addr, %src, %off;
    ld.global.{ty} %v, [%addr];
    {op}
    add.u64 %addr, %dst, %off;
    st.global.{ty} [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}
"""


STRUCTURAL = [
    ("scale_f32", "scale_f64"),
    ("mul_f32", "mul_f64"),
    ("complex_mul", "complex_mul_f64"),
    ("complex_mul_real", "complex_mul_real_f64"),
    ("magnitude", "magnitude_f64"),
    ("power_f32", "power_f64"),
    ("sqrt_f32", "sqrt_f64"),
    ("apply_window", "apply_window_f64"),
    ("reverse_f32", "reverse_f64"),
    ("unfold", "unfold_f64"),
    ("overlap_add", "overlap_add_f64"),
    ("sum_columns", "sum_columns_f64"),
    ("hilbert_mask", "hilbert_mask_f64"),
    ("welch_scale", "welch_scale_f64"),
    ("istft_normalize", "istft_normalize_f64"),
    ("reduce_count", "reduce_count_f64"),
]


def main() -> None:
    half = auxiliary("f32", 4)
    wide = half.split(".visible .entry widen_f16(")[0]
    narrow = ".visible .entry widen_f16(" + half.split(".visible .entry widen_f16(")[1]
    parts = [
        "// Generated by expand_kernels.py. Structural kernels are one template expanded to f64.",
        "// Appended to dsp.ptx. Dynamic shared memory is the Stockham workspace.",
        ".extern .shared .align 16 .b8 dynsmem[];",
        stockham("f32", 4, "stockham_f32"),
        stockham("f64", 8, "stockham_f64"),
        wide,
        auxiliary("f64", 8).split(".visible .entry widen_f16(")[0],
        narrow,
        math64(),
        reduce64(),
    ]
    for old, new in STRUCTURAL:
        parts.append(widen(extract(old), old, new))
    parts.append(dsp_next())
    text = "\n".join(parts)
    (ROOT / "dsp_extra.ptx").write_text(text, encoding="utf-8", newline="\n")
    (ROOT / "dsp_bf16.ptx").write_text(bf16(), encoding="utf-8", newline="\n")
    names = re.findall(r"\.visible \.entry (\w+)", text)
    print("extra", len(names))
    print(" ".join(names))


def zero_of(ty: str) -> str:
    return "0f00000000" if ty == "f32" else "0d0000000000000000"


def auxiliary(ty: str, sz: int) -> str:
    zero = zero_of(ty)
    return f"""
.visible .entry transpose_{ty}(
    .param .u64 src,
    .param .u64 dst,
    .param .u32 n1,
    .param .u32 n2,
    .param .u32 total)
{{
    .reg .pred %p;
    .reg .b32 %i, %n1, %n2, %span, %total, %stride, %tx, %bdx, %bx, %gdx, %local, %r, %c, %in, %out;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .{ty} %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n1, [n1];
    ld.param.u32 %n2, [n2];
    ld.param.u32 %total, [total];
    mul.lo.u32 %span, %n1, %n2;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %local, %i, %span;
    div.u32 %r, %local, %n2;
    rem.u32 %c, %local, %n2;
    mad.lo.u32 %in, %r, %n2, %c;
    sub.u32 %out, %i, %local;
    mad.lo.u32 %c, %c, %n1, %r;
    add.u32 %out, %out, %c;
    mul.wide.u32 %off, %in, {sz};
    // in index must include the batch base. local was stripped, so add it back.
    sub.u32 %in, %i, %local;
    mad.lo.u32 %in, %r, %n2, %c;
    bra loopfix;
loopfix:
    rem.u32 %local, %i, %span;
    div.u32 %r, %local, %n2;
    rem.u32 %c, %local, %n2;
    sub.u32 %in, %i, %local;
    mad.lo.u32 %in, %r, %n2, %in;
    add.u32 %in, %in, %c;
    mul.wide.u32 %off, %in, {sz};
    add.u64 %addr, %src, %off;
    ld.global.{ty} %v, [%addr];
    mad.lo.u32 %out, %c, %n1, %r;
    sub.u32 %c, %i, %local;
    add.u32 %out, %out, %c;
    mul.wide.u32 %off, %out, {sz};
    add.u64 %addr, %dst, %off;
    st.global.{ty} [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}

.visible .entry four_twiddle_{ty}(
    .param .u64 re,
    .param .u64 im,
    .param .u64 twr,
    .param .u64 twi,
    .param .u32 n2,
    .param .u32 span,
    .param .u32 total)
{{
    .reg .pred %p;
    .reg .b32 %i, %n2, %span, %total, %stride, %tx, %bdx, %bx, %gdx, %local, %r, %c, %k, %mask;
    .reg .b64 %re, %im, %twr, %twi, %addr, %off, %wide;
    .reg .{ty} %ar, %ai, %wr, %wi, %tr, %ti;
    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u64 %twr, [twr];
    ld.param.u64 %twi, [twi];
    ld.param.u32 %n2, [n2];
    ld.param.u32 %span, [span];
    ld.param.u32 %total, [total];
    sub.u32 %mask, %span, 1;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %local, %i, %span;
    div.u32 %r, %local, %n2;
    rem.u32 %c, %local, %n2;
    mul.wide.u32 %wide, %r, %c;
    cvt.u32.u64 %k, %wide;
    and.b32 %k, %k, %mask;
    mul.wide.u32 %off, %k, {sz};
    add.u64 %addr, %twr, %off;
    ld.global.{ty} %wr, [%addr];
    add.u64 %addr, %twi, %off;
    ld.global.{ty} %wi, [%addr];
    mul.wide.u32 %off, %i, {sz};
    add.u64 %addr, %re, %off;
    ld.global.{ty} %ar, [%addr];
    add.u64 %addr, %im, %off;
    ld.global.{ty} %ai, [%addr];
    mul.{ty} %tr, %ar, %wr;
    mul.{ty} %ti, %ai, %wi;
    sub.{ty} %tr, %tr, %ti;
    mul.{ty} %ti, %ar, %wi;
    mul.{ty} %wr, %ai, %wr;
    add.{ty} %ti, %ti, %wr;
    mul.wide.u32 %off, %i, {sz};
    add.u64 %addr, %re, %off;
    st.global.{ty} [%addr], %tr;
    add.u64 %addr, %im, %off;
    st.global.{ty} [%addr], %ti;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}

.visible .entry pack_pairs_{ty}(
    .param .u64 input,
    .param .u64 re,
    .param .u64 im,
    .param .u32 n,
    .param .u32 total)
{{
    .reg .pred %p;
    .reg .b32 %i, %n, %half, %total, %stride, %tx, %bdx, %bx, %gdx, %item, %k, %src, %twice;
    .reg .b64 %input, %re, %im, %addr, %off;
    .reg .{ty} %v;
    ld.param.u64 %input, [input];
    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    shr.u32 %half, %n, 1;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    div.u32 %item, %i, %half;
    rem.u32 %k, %i, %half;
    mad.lo.u32 %src, %item, %n, %k;
    add.u32 %src, %src, %k;
    mul.wide.u32 %off, %src, {sz};
    add.u64 %addr, %input, %off;
    ld.global.{ty} %v, [%addr];
    mul.wide.u32 %off, %i, {sz};
    add.u64 %addr, %re, %off;
    st.global.{ty} [%addr], %v;
    add.u32 %src, %src, 1;
    mul.wide.u32 %off, %src, {sz};
    add.u64 %addr, %input, %off;
    ld.global.{ty} %v, [%addr];
    mul.wide.u32 %off, %i, {sz};
    add.u64 %addr, %im, %off;
    st.global.{ty} [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}

.visible .entry unpack_pairs_{ty}(
    .param .u64 re,
    .param .u64 im,
    .param .u64 output,
    .param .u32 n,
    .param .u32 total)
{{
    .reg .pred %p;
    .reg .b32 %i, %n, %half, %total, %stride, %tx, %bdx, %bx, %gdx, %item, %k, %dst;
    .reg .b64 %re, %im, %output, %addr, %off;
    .reg .{ty} %v;
    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u64 %output, [output];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    shr.u32 %half, %n, 1;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    div.u32 %item, %i, %half;
    rem.u32 %k, %i, %half;
    mad.lo.u32 %dst, %item, %n, %k;
    add.u32 %dst, %dst, %k;
    mul.wide.u32 %off, %i, {sz};
    add.u64 %addr, %re, %off;
    ld.global.{ty} %v, [%addr];
    mul.wide.u32 %off, %dst, {sz};
    add.u64 %addr, %output, %off;
    st.global.{ty} [%addr], %v;
    add.u32 %dst, %dst, 1;
    mul.wide.u32 %off, %i, {sz};
    add.u64 %addr, %im, %off;
    ld.global.{ty} %v, [%addr];
    mul.wide.u32 %off, %dst, {sz};
    add.u64 %addr, %output, %off;
    st.global.{ty} [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}

.visible .entry real_post_{ty}(
    .param .u64 inre,
    .param .u64 inim,
    .param .u64 outre,
    .param .u64 outim,
    .param .u64 coeff,
    .param .u32 half,
    .param .u32 spec,
    .param .u32 total)
{{
    .reg .pred %p, %dc;
    .reg .b32 %i, %half, %spec, %total, %stride, %tx, %bdx, %bx, %gdx, %item, %k, %sym, %in, %out, %cidx;
    .reg .b64 %inre, %inim, %outre, %outim, %coeff, %addr, %off;
    .reg .{ty} %ar, %ai, %br, %bi, %xr, %xi, %yr, %yi, %tr, %ti;
    ld.param.u64 %inre, [inre];
    ld.param.u64 %inim, [inim];
    ld.param.u64 %outre, [outre];
    ld.param.u64 %outim, [outim];
    ld.param.u64 %coeff, [coeff];
    ld.param.u32 %half, [half];
    ld.param.u32 %spec, [spec];
    ld.param.u32 %total, [total];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    div.u32 %item, %i, %half;
    rem.u32 %k, %i, %half;
    shl.b32 %cidx, %k, 2;
    mul.wide.u32 %off, %cidx, {sz};
    add.u64 %addr, %coeff, %off;
    ld.global.{ty} %ar, [%addr];
    add.u32 %cidx, %cidx, 1;
    mul.wide.u32 %off, %cidx, {sz};
    add.u64 %addr, %coeff, %off;
    ld.global.{ty} %ai, [%addr];
    add.u32 %cidx, %cidx, 1;
    mul.wide.u32 %off, %cidx, {sz};
    add.u64 %addr, %coeff, %off;
    ld.global.{ty} %br, [%addr];
    add.u32 %cidx, %cidx, 1;
    mul.wide.u32 %off, %cidx, {sz};
    add.u64 %addr, %coeff, %off;
    ld.global.{ty} %bi, [%addr];
    mad.lo.u32 %in, %item, %half, %k;
    mul.wide.u32 %off, %in, {sz};
    add.u64 %addr, %inre, %off;
    ld.global.{ty} %xr, [%addr];
    add.u64 %addr, %inim, %off;
    ld.global.{ty} %xi, [%addr];
    setp.eq.u32 %dc, %k, 0;
    @%dc mov.u32 %sym, %in;
    @!%dc sub.u32 %sym, %half, %k;
    @!%dc mad.lo.u32 %sym, %item, %half, %sym;
    mul.wide.u32 %off, %sym, {sz};
    add.u64 %addr, %inre, %off;
    ld.global.{ty} %yr, [%addr];
    add.u64 %addr, %inim, %off;
    ld.global.{ty} %yi, [%addr];
    mul.{ty} %tr, %xr, %ar;
    mul.{ty} %ti, %xi, %ai;
    sub.{ty} %tr, %tr, %ti;
    mul.{ty} %ti, %yr, %br;
    add.{ty} %tr, %tr, %ti;
    mul.{ty} %ti, %yi, %bi;
    add.{ty} %tr, %tr, %ti;
    mul.{ty} %ti, %xi, %ar;
    mul.{ty} %yr, %xr, %ai;
    add.{ty} %ti, %ti, %yr;
    mad.lo.u32 %out, %item, %spec, %k;
    mul.wide.u32 %off, %sym, {sz};
    add.u64 %addr, %inre, %off;
    ld.global.{ty} %yr, [%addr];
    add.u64 %addr, %inim, %off;
    ld.global.{ty} %yi, [%addr];
    mul.{ty} %yr, %yr, %bi;
    add.{ty} %ti, %ti, %yr;
    mul.{ty} %yi, %yi, %br;
    sub.{ty} %ti, %ti, %yi;
    mul.wide.u32 %off, %out, {sz};
    add.u64 %addr, %outre, %off;
    st.global.{ty} [%addr], %tr;
    add.u64 %addr, %outim, %off;
    st.global.{ty} [%addr], %ti;
    @%dc add.u32 %out, %out, %half;
    @%dc mul.wide.u32 %off, %in, {sz};
    @%dc add.u64 %addr, %inre, %off;
    @%dc ld.global.{ty} %xr, [%addr];
    @%dc add.u64 %addr, %inim, %off;
    @%dc ld.global.{ty} %xi, [%addr];
    @%dc sub.{ty} %xr, %xr, %xi;
    @%dc mul.wide.u32 %off, %out, {sz};
    @%dc add.u64 %addr, %outre, %off;
    @%dc st.global.{ty} [%addr], %xr;
    @%dc add.u64 %addr, %outim, %off;
    @%dc mov.{ty} %xi, {zero};
    @%dc st.global.{ty} [%addr], %xi;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}

.visible .entry real_pre_{ty}(
    .param .u64 inre,
    .param .u64 inim,
    .param .u64 outre,
    .param .u64 outim,
    .param .u64 coeff,
    .param .u32 half,
    .param .u32 spec,
    .param .u32 total)
{{
    .reg .pred %p, %dc;
    .reg .b32 %i, %half, %spec, %total, %stride, %tx, %bdx, %bx, %gdx, %item, %k, %sym, %in, %out, %cidx;
    .reg .b64 %inre, %inim, %outre, %outim, %coeff, %addr, %off;
    .reg .{ty} %ar, %ai, %br, %bi, %xr, %xi, %yr, %yi, %tr, %ti;
    ld.param.u64 %inre, [inre];
    ld.param.u64 %inim, [inim];
    ld.param.u64 %outre, [outre];
    ld.param.u64 %outim, [outim];
    ld.param.u64 %coeff, [coeff];
    ld.param.u32 %half, [half];
    ld.param.u32 %spec, [spec];
    ld.param.u32 %total, [total];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    div.u32 %item, %i, %half;
    rem.u32 %k, %i, %half;
    shl.b32 %cidx, %k, 2;
    mul.wide.u32 %off, %cidx, {sz};
    add.u64 %addr, %coeff, %off;
    ld.global.{ty} %ar, [%addr];
    add.u32 %cidx, %cidx, 1;
    mul.wide.u32 %off, %cidx, {sz};
    add.u64 %addr, %coeff, %off;
    ld.global.{ty} %ai, [%addr];
    add.u32 %cidx, %cidx, 1;
    mul.wide.u32 %off, %cidx, {sz};
    add.u64 %addr, %coeff, %off;
    ld.global.{ty} %br, [%addr];
    add.u32 %cidx, %cidx, 1;
    mul.wide.u32 %off, %cidx, {sz};
    add.u64 %addr, %coeff, %off;
    ld.global.{ty} %bi, [%addr];
    mad.lo.u32 %in, %item, %spec, %k;
    mul.wide.u32 %off, %in, {sz};
    add.u64 %addr, %inre, %off;
    ld.global.{ty} %xr, [%addr];
    add.u64 %addr, %inim, %off;
    ld.global.{ty} %xi, [%addr];
    setp.eq.u32 %dc, %k, 0;
    @%dc add.u32 %sym, %in, %half;
    @!%dc sub.u32 %sym, %half, %k;
    @!%dc mad.lo.u32 %sym, %item, %spec, %sym;
    mul.wide.u32 %off, %sym, {sz};
    add.u64 %addr, %inre, %off;
    ld.global.{ty} %yr, [%addr];
    add.u64 %addr, %inim, %off;
    ld.global.{ty} %yi, [%addr];
    mul.{ty} %tr, %xr, %ar;
    mul.{ty} %ti, %xi, %ai;
    add.{ty} %tr, %tr, %ti;
    mul.{ty} %ti, %yr, %br;
    add.{ty} %tr, %tr, %ti;
    mul.{ty} %ti, %yi, %bi;
    sub.{ty} %tr, %tr, %ti;
    mul.{ty} %ti, %xi, %ar;
    mul.{ty} %yr, %xr, %ai;
    sub.{ty} %ti, %ti, %yr;
    mul.wide.u32 %off, %sym, {sz};
    add.u64 %addr, %inre, %off;
    ld.global.{ty} %yr, [%addr];
    add.u64 %addr, %inim, %off;
    ld.global.{ty} %yi, [%addr];
    mul.{ty} %yr, %yr, %bi;
    sub.{ty} %ti, %ti, %yr;
    mul.{ty} %yi, %yi, %br;
    sub.{ty} %ti, %ti, %yi;
    mad.lo.u32 %out, %item, %half, %k;
    mul.wide.u32 %off, %out, {sz};
    add.u64 %addr, %outre, %off;
    st.global.{ty} [%addr], %tr;
    add.u64 %addr, %outim, %off;
    st.global.{ty} [%addr], %ti;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}

.visible .entry widen_f16(
    .param .u64 src,
    .param .u64 dst,
    .param .u32 n)
{{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .b16 %h;
    .reg .f32 %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 2;
    add.u64 %addr, %src, %off;
    ld.global.b16 %h, [%addr];
    cvt.f32.f16 %v, %h;
    mul.wide.u32 %off, %i, 4;
    add.u64 %addr, %dst, %off;
    st.global.f32 [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}

.visible .entry narrow_f16(
    .param .u64 src,
    .param .u64 dst,
    .param .u32 n)
{{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .b16 %h;
    .reg .f32 %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 4;
    add.u64 %addr, %src, %off;
    ld.global.f32 %v, [%addr];
    cvt.rn.f16.f32 %h, %v;
    mul.wide.u32 %off, %i, 2;
    add.u64 %addr, %dst, %off;
    st.global.b16 [%addr], %h;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}}
"""


def math64() -> str:
    return r"""
.func (.reg .f64 d) dsin(.reg .f64 x)
{
    .reg .pred %hi, %lo;
    .reg .f64 %y, %y2, %s, %n, %pi, %half, %two, %neg;
    mov.f64 %y, x;
    mov.f64 %two, 0d401921FB54442D18;
    mov.f64 %neg, 0dC01921FB54442D18;
    mov.f64 %pi, 0d400921FB54442D18;
    mov.f64 %half, 0d3FF921FB54442D18;
    div.rn.f64 %n, %y, %two;
    cvt.rni.f64.f64 %n, %n;
    fma.rn.f64 %y, %n, %neg, %y;
    setp.gt.f64 %hi, %y, %half;
    setp.lt.f64 %lo, %y, 0dBFF921FB54442D18;
    @%hi sub.f64 %y, %pi, %y;
    @%lo add.f64 %n, %pi, %y;
    @%lo neg.f64 %y, %n;
    mul.f64 %y2, %y, %y;
    mov.f64 %s, 0dBB4761B41316381A;
    fma.rn.f64 %s, %y2, %s, 0d3BD71B8EF6DCF572;
    fma.rn.f64 %s, %y2, %s, 0dBC62F49B46814157;
    fma.rn.f64 %s, %y2, %s, 0d3CE952C77030AD4A;
    fma.rn.f64 %s, %y2, %s, 0dBD6AE7F3E733B81F;
    fma.rn.f64 %s, %y2, %s, 0d3DE6124613A86D09;
    fma.rn.f64 %s, %y2, %s, 0dBE5AE64567F544E4;
    fma.rn.f64 %s, %y2, %s, 0d3EC71DE3A556C734;
    fma.rn.f64 %s, %y2, %s, 0dBF2A01A01A01A01A;
    fma.rn.f64 %s, %y2, %s, 0d3F81111111111111;
    fma.rn.f64 %s, %y2, %s, 0dBFC5555555555555;
    fma.rn.f64 %s, %y2, %s, 0d3FF0000000000000;
    mul.f64 %s, %s, %y;
    mov.f64 d, %s;
    ret;
}

.visible .entry sin_f64(.param .u64 src, .param .u64 dst, .param .u32 n)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .f64 %v, %s;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %src, %off;
    ld.global.f64 %v, [%addr];
    call (%s), dsin, (%v);
    add.u64 %addr, %dst, %off;
    st.global.f64 [%addr], %s;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry cos_f64(.param .u64 src, .param .u64 dst, .param .u32 n)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .f64 %v, %s;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %src, %off;
    ld.global.f64 %v, [%addr];
    add.f64 %v, %v, 0d3FF921FB54442D18;
    call (%s), dsin, (%v);
    add.u64 %addr, %dst, %off;
    st.global.f64 [%addr], %s;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry polar_f64(
    .param .u64 mag, .param .u64 phase, .param .u64 re, .param .u64 im, .param .u32 n)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %mag, %phase, %re, %im, %addr, %off;
    .reg .f64 %m, %a, %s, %c;
    ld.param.u64 %mag, [mag];
    ld.param.u64 %phase, [phase];
    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %mag, %off;
    ld.global.f64 %m, [%addr];
    add.u64 %addr, %phase, %off;
    ld.global.f64 %a, [%addr];
    call (%s), dsin, (%a);
    add.f64 %c, %a, 0d3FF921FB54442D18;
    call (%c), dsin, (%c);
    mul.f64 %c, %c, %m;
    mul.f64 %s, %s, %m;
    add.u64 %addr, %re, %off;
    st.global.f64 [%addr], %c;
    add.u64 %addr, %im, %off;
    st.global.f64 [%addr], %s;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry log_floor_f64(
    .param .u64 src, .param .u64 dst, .param .f64 floor, .param .u32 n)
{
    .reg .pred %p, %sub, %big;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %k, %kk;
    .reg .b64 %src, %dst, %addr, %off, %bits, %mant, %expb;
    .reg .f64 %v, %floor, %f, %s, %inv, %ln2, %one, %e, %sqrt2, %negf;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.f64 %floor, [floor];
    ld.param.u32 %n, [n];
    mov.f64 %ln2, 0d3FE62E42FEFA39EF;
    mov.f64 %one, 0d3FF0000000000000;
    mov.f64 %sqrt2, 0d3FF6A09E667F3BCD;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %src, %off;
    ld.global.f64 %v, [%addr];
    max.f64 %v, %v, %floor;
    mov.b64 %bits, %v;
    shr.b64 %expb, %bits, 52;
    and.b64 %expb, %expb, 0x7ff;
    cvt.u32.u64 %k, %expb;
    setp.eq.u32 %sub, %k, 0;
    @%sub mul.f64 %v, %v, 0d4350000000000000;
    @%sub mov.b64 %bits, %v;
    @%sub shr.b64 %expb, %bits, 52;
    @%sub and.b64 %expb, %expb, 0x7ff;
    @%sub cvt.u32.u64 %k, %expb;
    @%sub sub.s32 %k, %k, 54;
    and.b64 %mant, %bits, 0x000fffffffffffff;
    or.b64 %mant, %mant, 0x3ff0000000000000;
    mov.b64 %v, %mant;
    sub.s32 %k, %k, 1023;
    setp.gt.f64 %big, %v, %sqrt2;
    @%big mul.f64 %v, %v, 0d3FE0000000000000;
    @%big add.s32 %k, %k, 1;
    sub.f64 %f, %v, %one;
    neg.f64 %negf, %f;
    mov.f64 %s, 0d3FA999999999999A;
    mov.u32 %kk, 39;
series:
    cvt.rn.f64.u32 %e, %kk;
    div.rn.f64 %inv, %one, %e;
    fma.rn.f64 %s, %s, %negf, %inv;
    sub.u32 %kk, %kk, 1;
    setp.ge.u32 %p, %kk, 1;
    @%p bra series;
seriesdone:
    mul.f64 %s, %s, %f;
    cvt.rn.f64.s32 %e, %k;
    fma.rn.f64 %s, %e, %ln2, %s;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %dst, %off;
    st.global.f64 [%addr], %s;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry atan2_f64(
    .param .u64 y, .param .u64 x, .param .u64 dst, .param .u32 n)
{
    .reg .pred %p, %negx, %posy, %zx, %zy, %gt1, %reduce;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %k;
    .reg .b64 %y, %x, %dst, %addr, %off;
    .reg .f64 %yv, %xv, %z, %extra, %poly, %p2, %term, %one, %pi, %half, %sixth, %sqrt3, %tan, %absy, %absx;
    ld.param.u64 %y, [y];
    ld.param.u64 %x, [x];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.f64 %one, 0d3FF0000000000000;
    mov.f64 %pi, 0d400921FB54442D18;
    mov.f64 %half, 0d3FF921FB54442D18;
    mov.f64 %sixth, 0d3FE0C152382D7365;
    mov.f64 %sqrt3, 0d3FFBB67AE8584CAA;
    mov.f64 %tan, 0d3FD126145E9ECD56;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %y, %off;
    ld.global.f64 %yv, [%addr];
    add.u64 %addr, %x, %off;
    ld.global.f64 %xv, [%addr];
    abs.f64 %absy, %yv;
    abs.f64 %absx, %xv;
    setp.eq.f64 %zx, %absx, 0d0000000000000000;
    setp.eq.f64 %zy, %absy, 0d0000000000000000;
    mov.f64 %poly, 0d0000000000000000;
    @%zx mov.f64 %poly, %half;
    and.pred %p, %zx, %zy;
    @%p mov.f64 %poly, 0d0000000000000000;
    @%zx bra quadrants;
    div.rn.f64 %z, %absy, %absx;
    mov.f64 %extra, 0d0000000000000000;
    setp.gt.f64 %gt1, %z, %one;
    @%gt1 div.rn.f64 %z, %one, %z;
    @%gt1 mov.f64 %extra, %half;
    setp.gt.f64 %reduce, %z, %tan;
    @%reduce mul.f64 %poly, %z, %sqrt3;
    @%reduce sub.f64 %poly, %poly, %one;
    @%reduce add.f64 %term, %z, %sqrt3;
    @%reduce div.rn.f64 %z, %poly, %term;
    @%reduce add.f64 %extra, %extra, %sixth;
    and.pred %p, %gt1, %reduce;
    @%p sub.f64 %extra, %extra, %sixth;
    @%p sub.f64 %extra, %extra, %sixth;
    mov.f64 %poly, %z;
    mov.f64 %p2, %z;
    mul.f64 %p2, %p2, %z;
    mov.u32 %k, 1;
    mov.f64 %term, %z;
atseries:
    add.u32 %k, %k, 2;
    mul.f64 %term, %term, %p2;
    cvt.rn.f64.u32 %absy, %k;
    div.rn.f64 %absy, %term, %absy;
    and.b32 %bdx, %k, 2;
    setp.eq.u32 %p, %bdx, 2;
    @%p sub.f64 %poly, %poly, %absy;
    @!%p add.f64 %poly, %poly, %absy;
    setp.lt.u32 %p, %k, 41;
    @%p bra atseries;
    @%gt1 sub.f64 %poly, %extra, %poly;
    @!%gt1 add.f64 %poly, %extra, %poly;
quadrants:
    setp.lt.f64 %negx, %xv, 0d0000000000000000;
    setp.lt.f64 %p, %yv, 0d0000000000000000;
    @%negx sub.f64 %absx, %pi, %poly;
    @%negx mov.f64 %poly, %absx;
    @%p neg.f64 %poly, %poly;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %dst, %off;
    st.global.f64 [%addr], %poly;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry random_phase_f64(
    .param .u64 dst, .param .u32 n, .param .u32 seed)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %h, %seed;
    .reg .b64 %dst, %addr, %off;
    .reg .f64 %u;
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %seed, [seed];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.lo.u32 %h, %i, 0x9E3779B9;
    add.u32 %h, %h, %seed;
    shl.b32 %bdx, %h, 13;
    xor.b32 %h, %h, %bdx;
    shr.u32 %bdx, %h, 17;
    xor.b32 %h, %h, %bdx;
    shl.b32 %bdx, %h, 5;
    xor.b32 %h, %h, %bdx;
    shr.u32 %h, %h, 9;
    cvt.rn.f64.u32 %u, %h;
    mul.f64 %u, %u, 0d3E80000000000000;
    mul.f64 %u, %u, 0d401921FB54442D18;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %dst, %off;
    st.global.f64 [%addr], %u;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}
"""


def reduce64() -> str:
    return r"""
.visible .entry reduce_f64(
    .param .u64 src,
    .param .u64 partial,
    .param .u32 n,
    .param .u32 trips,
    .param .u32 mode)
{
    .reg .pred %in, %isMax, %notMax, %doSum, %doMax, %p, %leader;
    .reg .b32 %k, %i, %gid, %n, %trips, %mode, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b32 %lane, %wib, %warp, %lo, %hi, %olo, %ohi;
    .reg .b64 %src, %partial, %addr, %off, %bits;
    .reg .f64 %acc, %v, %other;
    ld.param.u64 %src, [src];
    ld.param.u64 %partial, [partial];
    ld.param.u32 %n, [n];
    ld.param.u32 %trips, [trips];
    ld.param.u32 %mode, [mode];
    setp.eq.u32 %isMax, %mode, 1;
    not.pred %notMax, %isMax;
    mov.f64 %acc, 0d0000000000000000;
    @%isMax mov.f64 %acc, 0dFFF0000000000000;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %gid, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
    mov.u32 %k, 0;
loop:
    setp.ge.u32 %p, %k, %trips;
    @%p bra reduced;
    mad.lo.u32 %i, %k, %stride, %gid;
    setp.lt.u32 %in, %i, %n;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %src, %off;
    @%in ld.global.f64 %v, [%addr];
    and.pred %doSum, %in, %notMax;
    and.pred %doMax, %in, %isMax;
    @%doSum add.f64 %acc, %acc, %v;
    @%doMax max.f64 %acc, %acc, %v;
    add.u32 %k, %k, 1;
    bra loop;
reduced:
    mov.b64 {%lo, %hi}, %acc;
    shfl.sync.bfly.b32 %olo, %lo, 0x10, 0x1f, 0xffffffff;
    shfl.sync.bfly.b32 %ohi, %hi, 0x10, 0x1f, 0xffffffff;
    mov.b64 %other, {%olo, %ohi};
    @%isMax max.f64 %acc, %acc, %other;
    @%notMax add.f64 %acc, %acc, %other;
    mov.b64 {%lo, %hi}, %acc;
    shfl.sync.bfly.b32 %olo, %lo, 0x8, 0x1f, 0xffffffff;
    shfl.sync.bfly.b32 %ohi, %hi, 0x8, 0x1f, 0xffffffff;
    mov.b64 %other, {%olo, %ohi};
    @%isMax max.f64 %acc, %acc, %other;
    @%notMax add.f64 %acc, %acc, %other;
    mov.b64 {%lo, %hi}, %acc;
    shfl.sync.bfly.b32 %olo, %lo, 0x4, 0x1f, 0xffffffff;
    shfl.sync.bfly.b32 %ohi, %hi, 0x4, 0x1f, 0xffffffff;
    mov.b64 %other, {%olo, %ohi};
    @%isMax max.f64 %acc, %acc, %other;
    @%notMax add.f64 %acc, %acc, %other;
    mov.b64 {%lo, %hi}, %acc;
    shfl.sync.bfly.b32 %olo, %lo, 0x2, 0x1f, 0xffffffff;
    shfl.sync.bfly.b32 %ohi, %hi, 0x2, 0x1f, 0xffffffff;
    mov.b64 %other, {%olo, %ohi};
    @%isMax max.f64 %acc, %acc, %other;
    @%notMax add.f64 %acc, %acc, %other;
    mov.b64 {%lo, %hi}, %acc;
    shfl.sync.bfly.b32 %olo, %lo, 0x1, 0x1f, 0xffffffff;
    shfl.sync.bfly.b32 %ohi, %hi, 0x1, 0x1f, 0xffffffff;
    mov.b64 %other, {%olo, %ohi};
    @%isMax max.f64 %acc, %acc, %other;
    @%notMax add.f64 %acc, %acc, %other;
    mov.u32 %lane, %laneid;
    setp.eq.u32 %leader, %lane, 0;
    @!%leader bra done;
    shr.u32 %wib, %tx, 5;
    mad.lo.u32 %warp, %bx, 8, %wib;
    mul.wide.u32 %off, %warp, 8;
    add.u64 %addr, %partial, %off;
    st.global.f64 [%addr], %acc;
done:
    ret;
}

.visible .entry serial_f64(
    .param .u64 src, .param .u64 dst, .param .u32 n, .param .u32 mode)
{
    .reg .pred %p, %isMax;
    .reg .b32 %tx, %i, %n, %mode;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .f64 %acc, %v;
    mov.u32 %tx, %tid.x;
    setp.ne.u32 %p, %tx, 0;
    @%p bra done;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %mode, [mode];
    setp.eq.u32 %isMax, %mode, 1;
    mov.f64 %acc, 0d0000000000000000;
    @%isMax mov.f64 %acc, 0dFFF0000000000000;
    mov.u32 %i, 0;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra store;
    mul.wide.u32 %off, %i, 8;
    add.u64 %addr, %src, %off;
    ld.global.f64 %v, [%addr];
    @%isMax max.f64 %acc, %acc, %v;
    @!%isMax add.f64 %acc, %acc, %v;
    add.u32 %i, %i, 1;
    bra loop;
store:
    st.global.f64 [%dst], %acc;
done:
    ret;
}
"""


def bf16() -> str:
    return """
.version 7.4
.target sm_80
.address_size 64

.visible .entry widen_bf16(
    .param .u64 src, .param .u64 dst, .param .u32 n)
{
    .reg .pred %p;
    .reg .b16 %h;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .f32 %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 2;
    add.u64 %addr, %src, %off;
    ld.global.b16 %h, [%addr];
    cvt.f32.bf16 %v, %h;
    mul.wide.u32 %off, %i, 4;
    add.u64 %addr, %dst, %off;
    st.global.f32 [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry narrow_bf16(
    .param .u64 src, .param .u64 dst, .param .u32 n)
{
    .reg .pred %p;
    .reg .b16 %h;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .f32 %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, 4;
    add.u64 %addr, %src, %off;
    ld.global.f32 %v, [%addr];
    cvt.rn.bf16.f32 %h, %v;
    mul.wide.u32 %off, %i, 2;
    add.u64 %addr, %dst, %off;
    st.global.b16 [%addr], %h;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}
"""


def dsp_next() -> str:
    parts = []
    specs = (
        ("f32", "4", "0f00000000", "0f40000000", "0f3F000000"),
        ("f64", "8", "0d0000000000000000", "0d4000000000000000", "0d3FE0000000000000"),
    )
    for ty, sz, zero, two, half in specs:
        text = DSP_NEXT
        text = text.replace("@@TY@@", ty).replace("@@SZ@@", sz)
        text = text.replace("@@ZERO@@", zero).replace("@@TWO@@", two).replace("@@HALF@@", half)
        if ty == "f32":
            text = text.replace("@@TINY@@", "0f1E3CE508").replace("@@PI@@", "0f40490FDB")
            text = text.replace("@@TWOPI@@", "0f40C90FDB").replace("@@NEGTWOPI@@", "0fC0C90FDB")
            text = text.replace("@@HALFPI@@", "0f3FC90FDB")
        else:
            text = text.replace("@@TINY@@", "0d3BC79CA10C924223").replace("@@PI@@", "0d400921FB54442D18")
            text = text.replace("@@TWOPI@@", "0d401921FB54442D18").replace("@@NEGTWOPI@@", "0dC01921FB54442D18")
            text = text.replace("@@HALFPI@@", "0d3FF921FB54442D18")
        parts.append(text)
    parts.append(sinc_resample())
    parts.append(spectra_features())
    parts.append(linear_algebra())
    return "\n".join(parts)


def linear_algebra() -> str:
    """Tiled GEMM and the panel kernels used by Cholesky and LU.

    GEMM accumulates each 16-wide K tile in thread order, so one launch is deterministic.
    The panel kernels run on one thread. The trailing update is the tiled GEMM, not this code.
    """
    parts = []
    for ty, sz, zero, tile in (
        ("f32", "4", "0f00000000", "1024"),
        ("f64", "8", "0d0000000000000000", "2048"),
    ):
        parts.append(GEMM.replace("@@TY@@", ty).replace("@@SZ@@", sz).replace("@@ZERO@@", zero).replace("@@TILE@@", tile))
        parts.append(PACK.replace("@@TY@@", ty).replace("@@SZ@@", sz))
        parts.append(SUB_BLOCK.replace("@@TY@@", ty).replace("@@SZ@@", sz))
        parts.append(DIAG_ADD.replace("@@TY@@", ty).replace("@@SZ@@", sz))
        parts.append(MAX_ABS.replace("@@TY@@", ty).replace("@@SZ@@", sz).replace("@@ZERO@@", zero))
        parts.append(CHOL_PANEL.replace("@@TY@@", ty).replace("@@SZ@@", sz).replace("@@ZERO@@", zero))
        parts.append(CHOL_SOLVE.replace("@@TY@@", ty).replace("@@SZ@@", sz).replace("@@ZERO@@", zero))
        parts.append(LU_PANEL.replace("@@TY@@", ty).replace("@@SZ@@", sz).replace("@@ZERO@@", zero))
        parts.append(LU_SOLVE.replace("@@TY@@", ty).replace("@@SZ@@", sz).replace("@@ZERO@@", zero))
    return "\n".join(parts)


DSP_NEXT = r'''
.visible .entry direct_fir_@@TY@@(
    .param .u64 signal, .param .u64 kernel, .param .u64 dst,
    .param .u32 signalLen, .param .u32 kernelLen, .param .u32 outLen)
{
    .reg .pred %p, %skip;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %k, %klen, %slen, %idx;
    .reg .b64 %signal, %kernel, %dst, %addr, %off;
    .reg .@@TY@@ %sum, %a, %b;
    ld.param.u64 %signal, [signal];
    ld.param.u64 %kernel, [kernel];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %slen, [signalLen];
    ld.param.u32 %klen, [kernelLen];
    ld.param.u32 %n, [outLen];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mov.@@TY@@ %sum, @@ZERO@@;
    mov.u32 %k, 0;
kloop:
    setp.ge.u32 %p, %k, %klen;
    @%p bra kdone;
    setp.lt.u32 %skip, %i, %k;
    @%skip bra knext;
    sub.u32 %idx, %i, %k;
    setp.ge.u32 %skip, %idx, %slen;
    @%skip bra knext;
    mul.wide.u32 %off, %k, @@SZ@@;
    add.u64 %addr, %kernel, %off;
    ld.global.@@TY@@ %b, [%addr];
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %signal, %off;
    ld.global.@@TY@@ %a, [%addr];
    fma.rn.@@TY@@ %sum, %b, %a, %sum;
knext:
    add.u32 %k, %k, 1;
    bra kloop;
kdone:
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %sum;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry add_range_@@TY@@(
    .param .u64 dst, .param .u64 src, .param .u32 n)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %dst, %src, %addr, %off;
    .reg .@@TY@@ %a, %b;
    ld.param.u64 %dst, [dst];
    ld.param.u64 %src, [src];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %dst, %off;
    ld.global.@@TY@@ %a, [%addr];
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %b, [%addr];
    add.@@TY@@ %a, %a, %b;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %a;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry complex_mul_broadcast_@@TY@@(
    .param .u64 aRe, .param .u64 aIm, .param .u64 bRe, .param .u64 bIm,
    .param .u32 bins, .param .u32 n)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %bins, %k;
    .reg .b64 %aRe, %aIm, %bRe, %bIm, %addr, %off;
    .reg .@@TY@@ %ar, %ai, %br, %bi, %dr, %di;
    ld.param.u64 %aRe, [aRe];
    ld.param.u64 %aIm, [aIm];
    ld.param.u64 %bRe, [bRe];
    ld.param.u64 %bIm, [bIm];
    ld.param.u32 %bins, [bins];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    rem.u32 %k, %i, %bins;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %aRe, %off;
    ld.global.@@TY@@ %ar, [%addr];
    add.u64 %addr, %aIm, %off;
    ld.global.@@TY@@ %ai, [%addr];
    mul.wide.u32 %off, %k, @@SZ@@;
    add.u64 %addr, %bRe, %off;
    ld.global.@@TY@@ %br, [%addr];
    add.u64 %addr, %bIm, %off;
    ld.global.@@TY@@ %bi, [%addr];
    mul.@@TY@@ %dr, %ar, %br;
    neg.@@TY@@ %bi, %bi;
    fma.rn.@@TY@@ %dr, %ai, %bi, %dr;
    neg.@@TY@@ %bi, %bi;
    mul.@@TY@@ %di, %ar, %bi;
    fma.rn.@@TY@@ %di, %ai, %br, %di;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %aRe, %off;
    st.global.@@TY@@ [%addr], %dr;
    add.u64 %addr, %aIm, %off;
    st.global.@@TY@@ [%addr], %di;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry dct2_pack_@@TY@@(
    .param .u64 src, .param .u64 dst, .param .u32 n, .param .u32 total)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %half, %m, %frame, %base, %even, %odd, %rev;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    shr.u32 %half, %n, 1;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %m, %i, %half;
    div.u32 %frame, %i, %half;
    mul.lo.u32 %base, %frame, %n;
    add.u32 %even, %m, %m;
    add.u32 %even, %base, %even;
    mul.wide.u32 %off, %even, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %v, [%addr];
    add.u32 %rev, %base, %m;
    mul.wide.u32 %off, %rev, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %odd, %even, 1;
    mul.wide.u32 %off, %odd, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %v, [%addr];
    sub.u32 %rev, %n, 1;
    sub.u32 %rev, %rev, %m;
    add.u32 %rev, %base, %rev;
    mul.wide.u32 %off, %rev, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry dct2_twiddle_@@TY@@(
    .param .u64 re, .param .u64 im, .param .u64 cos, .param .u64 sin,
    .param .u64 dst, .param .u32 n, .param .u32 total)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %k;
    .reg .b64 %re, %im, %cos, %sin, %dst, %addr, %off;
    .reg .@@TY@@ %rv, %iv, %c, %s, %two, %v;
    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u64 %cos, [cos];
    ld.param.u64 %sin, [sin];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    mov.@@TY@@ %two, @@TWO@@;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %k, %i, %n;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %re, %off;
    ld.global.@@TY@@ %rv, [%addr];
    add.u64 %addr, %im, %off;
    ld.global.@@TY@@ %iv, [%addr];
    mul.wide.u32 %off, %k, @@SZ@@;
    add.u64 %addr, %cos, %off;
    ld.global.@@TY@@ %c, [%addr];
    add.u64 %addr, %sin, %off;
    ld.global.@@TY@@ %s, [%addr];
    mul.@@TY@@ %v, %rv, %c;
    fma.rn.@@TY@@ %v, %iv, %s, %v;
    mul.@@TY@@ %v, %v, %two;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry dct2_inv_pre_@@TY@@(
    .param .u64 src, .param .u64 re, .param .u64 im, .param .u64 cos, .param .u64 sin,
    .param .u32 n, .param .u32 total)
{
    .reg .pred %p, %dc;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %k;
    .reg .b64 %src, %re, %im, %cos, %sin, %addr, %off;
    .reg .@@TY@@ %v, %c, %s, %half;
    ld.param.u64 %src, [src];
    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u64 %cos, [cos];
    ld.param.u64 %sin, [sin];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    mov.@@TY@@ %half, @@HALF@@;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %k, %i, %n;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.wide.u32 %off, %k, @@SZ@@;
    add.u64 %addr, %cos, %off;
    ld.global.@@TY@@ %c, [%addr];
    add.u64 %addr, %sin, %off;
    ld.global.@@TY@@ %s, [%addr];
    mul.@@TY@@ %c, %v, %c;
    mul.@@TY@@ %s, %v, %s;
    setp.eq.u32 %dc, %k, 0;
    @%dc mul.@@TY@@ %c, %c, %half;
    @%dc mul.@@TY@@ %s, %s, %half;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %re, %off;
    st.global.@@TY@@ [%addr], %c;
    add.u64 %addr, %im, %off;
    st.global.@@TY@@ [%addr], %s;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry dct2_inv_unpack_@@TY@@(
    .param .u64 re, .param .u64 dst, .param .u32 n, .param .u32 total)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %half, %m, %frame, %base, %at, %rev;
    .reg .b64 %re, %dst, %addr, %off;
    .reg .@@TY@@ %v, %two;
    ld.param.u64 %re, [re];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    shr.u32 %half, %n, 1;
    mov.@@TY@@ %two, @@TWO@@;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %m, %i, %half;
    div.u32 %frame, %i, %half;
    mul.lo.u32 %base, %frame, %n;
    add.u32 %at, %base, %m;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %re, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.@@TY@@ %v, %v, %two;
    add.u32 %at, %m, %m;
    add.u32 %at, %base, %at;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    sub.u32 %rev, %n, 1;
    sub.u32 %rev, %rev, %m;
    add.u32 %at, %base, %rev;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %re, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.@@TY@@ %v, %v, %two;
    add.u32 %at, %m, %m;
    add.u32 %at, %at, 1;
    add.u32 %at, %base, %at;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry dct4_pre_@@TY@@(
    .param .u64 src, .param .u64 re, .param .u64 im, .param .u64 cos, .param .u64 sin,
    .param .u32 n, .param .u32 total)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %half, %m, %frame, %inBase, %outBase, %at;
    .reg .b64 %src, %re, %im, %cos, %sin, %addr, %off;
    .reg .@@TY@@ %rv, %iv, %c, %s, %two, %tr, %ti;
    ld.param.u64 %src, [src];
    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u64 %cos, [cos];
    ld.param.u64 %sin, [sin];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    shr.u32 %half, %n, 1;
    mov.@@TY@@ %two, @@TWO@@;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %m, %i, %half;
    div.u32 %frame, %i, %half;
    mul.lo.u32 %inBase, %frame, %n;
    mul.lo.u32 %outBase, %frame, %half;
    add.u32 %at, %m, %m;
    add.u32 %at, %inBase, %at;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %rv, [%addr];
    sub.u32 %at, %n, 1;
    sub.u32 %at, %at, %m;
    sub.u32 %at, %at, %m;
    add.u32 %at, %inBase, %at;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %iv, [%addr];
    mul.wide.u32 %off, %m, @@SZ@@;
    add.u64 %addr, %cos, %off;
    ld.global.@@TY@@ %c, [%addr];
    add.u64 %addr, %sin, %off;
    ld.global.@@TY@@ %s, [%addr];
    mul.@@TY@@ %tr, %rv, %c;
    fma.rn.@@TY@@ %tr, %iv, %s, %tr;
    mul.@@TY@@ %tr, %tr, %two;
    mul.@@TY@@ %ti, %iv, %c;
    neg.@@TY@@ %s, %s;
    fma.rn.@@TY@@ %ti, %rv, %s, %ti;
    mul.@@TY@@ %ti, %ti, %two;
    add.u32 %at, %outBase, %m;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %re, %off;
    st.global.@@TY@@ [%addr], %tr;
    add.u64 %addr, %im, %off;
    st.global.@@TY@@ [%addr], %ti;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry dct4_post_@@TY@@(
    .param .u64 re, .param .u64 im, .param .u64 cos, .param .u64 sin,
    .param .u64 dst, .param .u32 n, .param .u32 total)
{
    .reg .pred %p, %odd;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %half, %k, %frame, %src, %inBase, %outBase, %bit;
    .reg .b64 %re, %im, %cos, %sin, %dst, %addr, %off;
    .reg .@@TY@@ %rv, %iv, %c, %s, %v;
    ld.param.u64 %re, [re];
    ld.param.u64 %im, [im];
    ld.param.u64 %cos, [cos];
    ld.param.u64 %sin, [sin];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    shr.u32 %half, %n, 1;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %k, %i, %n;
    div.u32 %frame, %i, %n;
    mul.lo.u32 %inBase, %frame, %half;
    mul.lo.u32 %outBase, %frame, %n;
    and.b32 %bit, %k, 1;
    setp.ne.u32 %odd, %bit, 0;
    shr.u32 %src, %k, 1;
    @%odd sub.u32 %src, %half, %src;
    @%odd sub.u32 %src, %src, 1;
    add.u32 %src, %inBase, %src;
    mul.wide.u32 %off, %src, @@SZ@@;
    add.u64 %addr, %re, %off;
    ld.global.@@TY@@ %rv, [%addr];
    add.u64 %addr, %im, %off;
    ld.global.@@TY@@ %iv, [%addr];
    sub.u32 %src, %src, %inBase;
    mul.wide.u32 %off, %src, @@SZ@@;
    add.u64 %addr, %cos, %off;
    ld.global.@@TY@@ %c, [%addr];
    add.u64 %addr, %sin, %off;
    ld.global.@@TY@@ %s, [%addr];
    mul.@@TY@@ %v, %rv, %c;
    fma.rn.@@TY@@ %v, %iv, %s, %v;
    @%odd mul.@@TY@@ %v, %rv, %s;
    @%odd neg.@@TY@@ %c, %c;
    @%odd fma.rn.@@TY@@ %v, %iv, %c, %v;
    add.u32 %k, %outBase, %k;
    mul.wide.u32 %off, %k, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry mdct_pre_@@TY@@(
    .param .u64 src, .param .u64 dst, .param .u32 n, .param .u32 total)
{
    .reg .pred %p, %lo;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %half, %local, %frame, %inBase, %outAt, %idx, %three;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %a, %b, %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    shr.u32 %half, %n, 1;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %local, %i, %n;
    div.u32 %frame, %i, %n;
    mul.lo.u32 %inBase, %frame, %n;
    add.u32 %inBase, %inBase, %inBase;
    mul.lo.u32 %three, %n, 3;
    shr.u32 %three, %three, 1;
    setp.lt.u32 %lo, %local, %half;
    @%lo sub.u32 %idx, %three, 1;
    @%lo sub.u32 %idx, %idx, %local;
    @%lo add.u32 %idx, %inBase, %idx;
    @%lo mul.wide.u32 %off, %idx, @@SZ@@;
    @%lo add.u64 %addr, %src, %off;
    @%lo ld.global.@@TY@@ %a, [%addr];
    @%lo neg.@@TY@@ %a, %a;
    @%lo add.u32 %idx, %three, %local;
    @%lo add.u32 %idx, %inBase, %idx;
    @%lo mul.wide.u32 %off, %idx, @@SZ@@;
    @%lo add.u64 %addr, %src, %off;
    @%lo ld.global.@@TY@@ %b, [%addr];
    @%lo sub.@@TY@@ %v, %a, %b;
    @%lo bra store;
    sub.u32 %idx, %local, %half;
    add.u32 %idx, %inBase, %idx;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %a, [%addr];
    sub.u32 %idx, %three, 1;
    sub.u32 %idx, %idx, %local;
    add.u32 %idx, %inBase, %idx;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %b, [%addr];
    sub.@@TY@@ %v, %a, %b;
store:
    mul.lo.u32 %outAt, %frame, %n;
    add.u32 %outAt, %outAt, %local;
    mul.wide.u32 %off, %outAt, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry mdct_post_@@TY@@(
    .param .u64 src, .param .u64 dst, .param .u32 n, .param .u32 total)
{
    .reg .pred %p, %a, %b, %c;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %half, %local, %frame, %inBase, %outAt, %idx, %three;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    shr.u32 %half, %n, 1;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    add.u32 %three, %n, %n;
    rem.u32 %local, %i, %three;
    div.u32 %frame, %i, %three;
    mul.lo.u32 %inBase, %frame, %n;
    mul.lo.u32 %three, %n, 3;
    shr.u32 %three, %three, 1;
    setp.lt.u32 %a, %local, %half;
    setp.lt.u32 %b, %local, %n;
    setp.lt.u32 %c, %local, %three;
    @%a add.u32 %idx, %half, %local;
    @%a bra load;
    @%b sub.u32 %idx, %three, 1;
    @%b sub.u32 %idx, %idx, %local;
    @%b bra load;
    @%c sub.u32 %idx, %local, %n;
    @%c sub.u32 %idx, %half, %idx;
    @%c sub.u32 %idx, %idx, 1;
    @%c bra load;
    sub.u32 %idx, %local, %three;
load:
    add.u32 %idx, %inBase, %idx;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %v, [%addr];
    @!%a neg.@@TY@@ %v, %v;
    mul.lo.u32 %outAt, %frame, %n;
    add.u32 %outAt, %outAt, %outAt;
    add.u32 %outAt, %outAt, %local;
    mul.wide.u32 %off, %outAt, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry gemv_@@TY@@(
    .param .u64 matrix, .param .u64 x, .param .u64 y, .param .u32 n, .param .u32 total)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %total, %stride, %tx, %bdx, %bx, %gdx, %k, %frame, %col, %at;
    .reg .b64 %matrix, %x, %y, %addr, %off;
    .reg .@@TY@@ %sum, %a, %b;
    ld.param.u64 %matrix, [matrix];
    ld.param.u64 %x, [x];
    ld.param.u64 %y, [y];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %k, %i, %n;
    div.u32 %frame, %i, %n;
    mov.@@TY@@ %sum, @@ZERO@@;
    mov.u32 %col, 0;
col:
    setp.ge.u32 %p, %col, %n;
    @%p bra coldone;
    mul.lo.u32 %at, %k, %n;
    add.u32 %at, %at, %col;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %matrix, %off;
    ld.global.@@TY@@ %a, [%addr];
    mul.lo.u32 %at, %frame, %n;
    add.u32 %at, %at, %col;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %x, %off;
    ld.global.@@TY@@ %b, [%addr];
    fma.rn.@@TY@@ %sum, %a, %b, %sum;
    add.u32 %col, %col, 1;
    bra col;
coldone:
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %y, %off;
    st.global.@@TY@@ [%addr], %sum;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry filterbank_@@TY@@(
    .param .u64 spectrum, .param .u64 weights, .param .u64 bands,
    .param .u32 bins, .param .u32 filters, .param .u32 total)
{
    .reg .pred %p;
    .reg .b32 %i, %stride, %tx, %bdx, %bx, %gdx, %bins, %filters, %n, %f, %frame, %j, %at;
    .reg .b64 %spectrum, %weights, %bands, %addr, %off;
    .reg .@@TY@@ %sum, %a, %b;
    ld.param.u64 %spectrum, [spectrum];
    ld.param.u64 %weights, [weights];
    ld.param.u64 %bands, [bands];
    ld.param.u32 %bins, [bins];
    ld.param.u32 %filters, [filters];
    ld.param.u32 %n, [total];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    rem.u32 %f, %i, %filters;
    div.u32 %frame, %i, %filters;
    mov.@@TY@@ %sum, @@ZERO@@;
    mov.u32 %j, 0;
jloop:
    setp.ge.u32 %p, %j, %bins;
    @%p bra jdone;
    mul.lo.u32 %at, %f, %bins;
    add.u32 %at, %at, %j;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %weights, %off;
    ld.global.@@TY@@ %a, [%addr];
    mul.lo.u32 %at, %frame, %bins;
    add.u32 %at, %at, %j;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %spectrum, %off;
    ld.global.@@TY@@ %b, [%addr];
    fma.rn.@@TY@@ %sum, %a, %b, %sum;
    add.u32 %j, %j, 1;
    bra jloop;
jdone:
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %bands, %off;
    st.global.@@TY@@ [%addr], %sum;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry take_prefix_@@TY@@(
    .param .u64 src, .param .u64 dst, .param .u32 n, .param .u32 keep, .param .u32 total)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %keep, %total, %k, %frame, %at;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    ld.param.u32 %keep, [keep];
    ld.param.u32 %total, [total];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %k, %i, %keep;
    div.u32 %frame, %i, %keep;
    mul.lo.u32 %at, %frame, %n;
    add.u32 %at, %at, %k;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry dct2_norm_@@TY@@(
    .param .u64 data, .param .u32 n, .param .u32 total, .param .@@TY@@ scale, .param .@@TY@@ dc)
{
    .reg .pred %p, %isdc;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %k, %total;
    .reg .b64 %data, %addr, %off;
    .reg .@@TY@@ %v, %scale, %dc;
    ld.param.u64 %data, [data];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    ld.param.@@TY@@ %scale, [scale];
    ld.param.@@TY@@ %dc, [dc];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %k, %i, %n;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %data, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.@@TY@@ %v, %v, %scale;
    setp.eq.u32 %isdc, %k, 0;
    @%isdc mul.@@TY@@ %v, %v, %dc;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry dct_inv_norm_@@TY@@(
    .param .u64 data, .param .u64 source, .param .u32 n, .param .u32 total,
    .param .@@TY@@ norm, .param .@@TY@@ norm0)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %frame, %total, %at;
    .reg .b64 %data, %source, %addr, %off;
    .reg .@@TY@@ %v, %dc, %norm, %norm0;
    ld.param.u64 %data, [data];
    ld.param.u64 %source, [source];
    ld.param.u32 %n, [n];
    ld.param.u32 %total, [total];
    ld.param.@@TY@@ %norm, [norm];
    ld.param.@@TY@@ %norm0, [norm0];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    div.u32 %frame, %i, %n;
    mul.lo.u32 %at, %frame, %n;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %source, %off;
    ld.global.@@TY@@ %dc, [%addr];
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %data, %off;
    ld.global.@@TY@@ %v, [%addr];
    sub.@@TY@@ %v, %v, %dc;
    mul.@@TY@@ %v, %v, %norm;
    fma.rn.@@TY@@ %v, %dc, %norm0, %v;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry frame_window_@@TY@@(
    .param .u64 signal, .param .u64 window, .param .u64 frames,
    .param .u32 frameSize, .param .u32 fft, .param .u32 hop,
    .param .u32 frameOffset, .param .u32 signalLength, .param .u32 total)
{
    .reg .pred %p, %pad, %past;
    .reg .b32 %i, %stride, %tx, %bdx, %bx, %gdx, %frameSize, %fft, %hop, %offset, %slen, %total;
    .reg .b32 %s, %frame, %src;
    .reg .b64 %signal, %window, %frames, %addr, %off;
    .reg .@@TY@@ %v, %w;
    ld.param.u64 %signal, [signal];
    ld.param.u64 %window, [window];
    ld.param.u64 %frames, [frames];
    ld.param.u32 %frameSize, [frameSize];
    ld.param.u32 %fft, [fft];
    ld.param.u32 %hop, [hop];
    ld.param.u32 %offset, [frameOffset];
    ld.param.u32 %slen, [signalLength];
    ld.param.u32 %total, [total];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %s, %i, %fft;
    div.u32 %frame, %i, %fft;
    add.u32 %frame, %frame, %offset;
    mov.@@TY@@ %v, @@ZERO@@;
    setp.ge.u32 %pad, %s, %frameSize;
    @%pad bra store;
    mad.lo.u32 %src, %frame, %hop, %s;
    setp.ge.u32 %past, %src, %slen;
    @%past bra store;
    mul.wide.u32 %off, %src, @@SZ@@;
    add.u64 %addr, %signal, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.wide.u32 %off, %s, @@SZ@@;
    add.u64 %addr, %window, %off;
    ld.global.@@TY@@ %w, [%addr];
    mul.@@TY@@ %v, %v, %w;
store:
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %frames, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry pack_ola_@@TY@@(
    .param .u64 signal, .param .u64 blocks,
    .param .u32 origin, .param .u32 hop, .param .u32 fft, .param .u32 signalLength, .param .u32 total)
{
    .reg .pred %p, %pad, %past;
    .reg .b32 %i, %stride, %tx, %bdx, %bx, %gdx, %origin, %hop, %fft, %slen, %total, %s, %frame, %src;
    .reg .b64 %signal, %blocks, %addr, %off;
    .reg .@@TY@@ %v;
    ld.param.u64 %signal, [signal];
    ld.param.u64 %blocks, [blocks];
    ld.param.u32 %origin, [origin];
    ld.param.u32 %hop, [hop];
    ld.param.u32 %fft, [fft];
    ld.param.u32 %slen, [signalLength];
    ld.param.u32 %total, [total];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %total;
    @%p bra done;
    rem.u32 %s, %i, %fft;
    div.u32 %frame, %i, %fft;
    mov.@@TY@@ %v, @@ZERO@@;
    setp.ge.u32 %pad, %s, %hop;
    @%pad bra store;
    mad.lo.u32 %src, %frame, %hop, %s;
    add.u32 %src, %src, %origin;
    setp.ge.u32 %past, %src, %slen;
    @%past bra store;
    mul.wide.u32 %off, %src, @@SZ@@;
    add.u64 %addr, %signal, %off;
    ld.global.@@TY@@ %v, [%addr];
store:
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %blocks, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry pack_ols_@@TY@@(
    .param .u64 signal, .param .u64 tail, .param .u64 block,
    .param .u32 origin, .param .u32 tailLen, .param .u32 fft, .param .u32 signalLength)
{
    .reg .pred %p, %head, %past;
    .reg .b32 %i, %stride, %tx, %bdx, %bx, %gdx, %origin, %tailLen, %fft, %slen, %src;
    .reg .b64 %signal, %tail, %block, %addr, %off;
    .reg .@@TY@@ %v;
    ld.param.u64 %signal, [signal];
    ld.param.u64 %tail, [tail];
    ld.param.u64 %block, [block];
    ld.param.u32 %origin, [origin];
    ld.param.u32 %tailLen, [tailLen];
    ld.param.u32 %fft, [fft];
    ld.param.u32 %slen, [signalLength];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %fft;
    @%p bra done;
    setp.lt.u32 %head, %i, %tailLen;
    @%head bra fromtail;
    sub.u32 %src, %i, %tailLen;
    add.u32 %src, %src, %origin;
    mov.@@TY@@ %v, @@ZERO@@;
    setp.ge.u32 %past, %src, %slen;
    @%past bra store;
    mul.wide.u32 %off, %src, @@SZ@@;
    add.u64 %addr, %signal, %off;
    ld.global.@@TY@@ %v, [%addr];
    bra store;
fromtail:
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %tail, %off;
    ld.global.@@TY@@ %v, [%addr];
store:
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %block, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry cross_bins_@@TY@@(
    .param .u64 reX, .param .u64 imX, .param .u64 reY, .param .u64 imY,
    .param .u64 pxx, .param .u64 pyy, .param .u64 cre, .param .u64 cim,
    .param .u32 n)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %reX, %imX, %reY, %imY, %pxx, %pyy, %cre, %cim, %addr, %off;
    .reg .@@TY@@ %rx, %ix, %ry, %iy, %a, %b;
    ld.param.u64 %reX, [reX];
    ld.param.u64 %imX, [imX];
    ld.param.u64 %reY, [reY];
    ld.param.u64 %imY, [imY];
    ld.param.u64 %pxx, [pxx];
    ld.param.u64 %pyy, [pyy];
    ld.param.u64 %cre, [cre];
    ld.param.u64 %cim, [cim];
    ld.param.u32 %n, [n];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %reX, %off;
    ld.global.@@TY@@ %rx, [%addr];
    add.u64 %addr, %imX, %off;
    ld.global.@@TY@@ %ix, [%addr];
    add.u64 %addr, %reY, %off;
    ld.global.@@TY@@ %ry, [%addr];
    add.u64 %addr, %imY, %off;
    ld.global.@@TY@@ %iy, [%addr];
    mul.@@TY@@ %a, %rx, %rx;
    fma.rn.@@TY@@ %a, %ix, %ix, %a;
    add.u64 %addr, %pxx, %off;
    st.global.@@TY@@ [%addr], %a;
    mul.@@TY@@ %a, %ry, %ry;
    fma.rn.@@TY@@ %a, %iy, %iy, %a;
    add.u64 %addr, %pyy, %off;
    st.global.@@TY@@ [%addr], %a;
    mul.@@TY@@ %a, %rx, %ry;
    fma.rn.@@TY@@ %a, %ix, %iy, %a;
    add.u64 %addr, %cre, %off;
    st.global.@@TY@@ [%addr], %a;
    mul.@@TY@@ %a, %rx, %iy;
    neg.@@TY@@ %b, %ix;
    fma.rn.@@TY@@ %a, %b, %ry, %a;
    add.u64 %addr, %cim, %off;
    st.global.@@TY@@ [%addr], %a;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry coherence_@@TY@@(
    .param .u64 pxx, .param .u64 pyy, .param .u64 cre, .param .u64 cim,
    .param .u64 dst, .param .u32 n)
{
    .reg .pred %p, %px, %py, %bad;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %pxx, %pyy, %cre, %cim, %dst, %addr, %off;
    .reg .@@TY@@ %pxv, %pyv, %cr, %ci, %num, %den, %z;
    ld.param.u64 %pxx, [pxx];
    ld.param.u64 %pyy, [pyy];
    ld.param.u64 %cre, [cre];
    ld.param.u64 %cim, [cim];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.@@TY@@ %z, @@ZERO@@;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %pxx, %off;
    ld.global.@@TY@@ %pxv, [%addr];
    add.u64 %addr, %pyy, %off;
    ld.global.@@TY@@ %pyv, [%addr];
    add.u64 %addr, %cre, %off;
    ld.global.@@TY@@ %cr, [%addr];
    add.u64 %addr, %cim, %off;
    ld.global.@@TY@@ %ci, [%addr];
    setp.le.@@TY@@ %px, %pxv, %z;
    setp.le.@@TY@@ %py, %pyv, %z;
    or.pred %bad, %px, %py;
    @%bad mov.@@TY@@ %num, @@ZERO@@;
    @%bad bra cohereStore;
    mul.@@TY@@ %den, %pxv, %pyv;
    mul.@@TY@@ %num, %cr, %cr;
    fma.rn.@@TY@@ %num, %ci, %ci, %num;
    div.rn.@@TY@@ %num, %num, %den;
cohereStore:
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %num;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry transfer_@@TY@@(
    .param .u64 pxx, .param .u64 cre, .param .u64 cim,
    .param .u64 dre, .param .u64 dim, .param .u32 n)
{
    .reg .pred %p, %bad;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %pxx, %cre, %cim, %dre, %dim, %addr, %off;
    .reg .@@TY@@ %pxv, %cr, %ci, %z;
    ld.param.u64 %pxx, [pxx];
    ld.param.u64 %cre, [cre];
    ld.param.u64 %cim, [cim];
    ld.param.u64 %dre, [dre];
    ld.param.u64 %dim, [dim];
    ld.param.u32 %n, [n];
    mov.@@TY@@ %z, @@ZERO@@;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %pxx, %off;
    ld.global.@@TY@@ %pxv, [%addr];
    add.u64 %addr, %cre, %off;
    ld.global.@@TY@@ %cr, [%addr];
    add.u64 %addr, %cim, %off;
    ld.global.@@TY@@ %ci, [%addr];
    setp.le.@@TY@@ %bad, %pxv, %z;
    @%bad mov.@@TY@@ %cr, @@ZERO@@;
    @%bad mov.@@TY@@ %ci, @@ZERO@@;
    @%bad bra transferStore;
    div.rn.@@TY@@ %cr, %cr, %pxv;
    div.rn.@@TY@@ %ci, %ci, %pxv;
transferStore:
    add.u64 %addr, %dre, %off;
    st.global.@@TY@@ [%addr], %cr;
    add.u64 %addr, %dim, %off;
    st.global.@@TY@@ [%addr], %ci;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry upsample_@@TY@@(
    .param .u64 src, .param .u64 dst, .param .u32 length, .param .u32 factor)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %factor, %at;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %v, %scale;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [length];
    ld.param.u32 %factor, [factor];
    cvt.rn.@@TY@@.u32 %scale, %factor;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.@@TY@@ %v, %v, %scale;
    mul.lo.u32 %at, %i, %factor;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}

.visible .entry decimate_@@TY@@(
    .param .u64 src, .param .u64 dst, .param .u32 count, .param .u32 factor)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %factor, %at;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [count];
    ld.param.u32 %factor, [factor];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mul.lo.u32 %at, %i, %factor;
    mul.wide.u32 %off, %at, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}
'''


def sinc_resample() -> str:
    return sinc_body("f32") + "\n" + sinc_body("f64")


def float_sine(dst: str) -> str:
    lines = [
        "    mov.f32 %fy, %angf;",
        "    div.rn.f32 %fn, %fy, 0f40C90FDB;",
        "    cvt.rni.f32.f32 %fn, %fn;",
        "    fma.rn.f32 %fy, %fn, 0fC0C90FDB, %fy;",
        "    setp.gt.f32 %fhi, %fy, 0f3FC90FDB;",
        "    setp.lt.f32 %flo, %fy, 0fBFC90FDB;",
        "    @%fhi sub.f32 %fy, 0f40490FDB, %fy;",
        "    @%flo add.f32 %ft, 0f40490FDB, %fy;",
        "    @%flo neg.f32 %fy, %ft;",
        "    mul.f32 %fy2, %fy, %fy;",
        "    mov.f32 %fs, 0f9A3B0DA1;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0f1EB8DC78;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0fA317A4DA;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0f274A963C;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0fAB573F9F;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0f2F309231;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0fB2D7322B;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0f3638EF1D;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0fB9500D01;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0f3C088889;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0fBE2AAAAB;",
        "    fma.rn.f32 %fs, %fy2, %fs, 0f3F800000;",
        "    mul.f32 " + dst + ", %fs, %fy;",
    ]
    return "\n".join(lines)


def sinc_body(ty: str) -> str:
    if ty == "f32":
        size = "4"
        zero = "0f00000000"
        half = "0f3F000000"
        pi = "0f40490FDB"
        tiny = "0f1E3CE508"
        floor = "    cvt.f64.f32 %xd, %x;\n    cvt.rmi.s32.f64 %base, %xd;"
        cosine = "    add.f32 %angf, %ang, 0f3FC90FDB;\n" + float_sine("%cf") + "\n    mov.f32 %c, %cf;"
        sine = "    mul.f32 %angf, %t, 0f40490FDB;\n" + float_sine("%sf") + "\n    mov.f32 %s, %sf;"
        extra = """    .reg .pred %fhi, %flo;
    .reg .f32 %angf, %qf, %cf, %sf, %fy, %fn, %fy2, %fs, %ft;
    .reg .f64 %xd;"""
    else:
        size = "8"
        zero = "0d0000000000000000"
        half = "0d3FE0000000000000"
        pi = "0d400921FB54442D18"
        tiny = "0d3BC79CA10C924223"
        floor = "    mov.f64 %xd, %x;\n    cvt.rmi.s32.f64 %base, %xd;"
        cosine = """    add.f64 %angd, %ang, 0d3FF921FB54442D18;
    call (%sd), dsin, (%angd);
    mov.f64 %c, %sd;"""
        sine = """    mul.f64 %angd, %t, 0d400921FB54442D18;
    call (%sd), dsin, (%angd);
    mov.f64 %s, %sd;"""
        extra = """    .reg .f64 %xd, %angd, %sd;"""

    return f"""
.visible .entry sinc_resample_{ty}(
    .param .u64 src, .param .u64 dst,
    .param .u32 srcLen, .param .u32 dstLen, .param .u32 order,
    .param .{ty} step)
{{
    .reg .pred %p, %tapDone, %neg, %past, %skip, %small;
    .reg .b32 %n, %stride, %tx, %bdx, %bx, %gdx, %srcLen, %dstLen, %order;
    .reg .b32 %tap, %limit, %j, %lenS, %zero, %base;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .{ty} %step, %x, %acc, %t, %jf, %orderF, %ang, %c, %w, %s, %sample, %term, %one, %pi, %mag, %prod;
{extra}
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %srcLen, [srcLen];
    ld.param.u32 %dstLen, [dstLen];
    ld.param.u32 %order, [order];
    ld.param.{ty} %step, [step];
    mov.{ty} %one, {half};
    add.{ty} %one, %one, %one;
    mov.{ty} %pi, {pi};
    mov.u32 %zero, 0;
    sub.s32 %limit, %zero, %order;
    cvt.rn.{ty}.u32 %orderF, %order;
    cvt.s32.u32 %lenS, %srcLen;
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %n, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
loop:
    setp.ge.u32 %p, %n, %dstLen;
    @%p bra done;
    cvt.rn.{ty}.u32 %x, %n;
    mul.{ty} %x, %x, %step;
{floor}
    mov.{ty} %acc, {zero};
    mov.s32 %tap, %limit;
taps:
    setp.ge.s32 %tapDone, %tap, %order;
    @%tapDone bra store;
    sub.s32 %j, %base, %tap;
    setp.lt.s32 %neg, %j, 0;
    setp.ge.s32 %past, %j, %lenS;
    or.pred %skip, %neg, %past;
    @%skip bra nextTap;
    cvt.rn.{ty}.s32 %jf, %j;
    sub.{ty} %t, %x, %jf;
    div.rn.{ty} %ang, %t, %orderF;
    mul.{ty} %ang, %ang, %pi;
{cosine}
    add.{ty} %w, %one, %c;
    mul.{ty} %w, %w, {half};
    abs.{ty} %mag, %t;
    setp.gt.{ty} %small, %mag, {tiny};
    @%small bra doSinc;
    mov.{ty} %s, %one;
    bra sincReady;
doSinc:
{sine}
    mul.{ty} %prod, %pi, %t;
    div.rn.{ty} %s, %s, %prod;
sincReady:
    mul.wide.u32 %off, %j, {size};
    add.u64 %addr, %src, %off;
    ld.global.{ty} %sample, [%addr];
    mul.{ty} %term, %w, %s;
    mul.{ty} %term, %term, %sample;
    add.{ty} %acc, %acc, %term;
nextTap:
    add.s32 %tap, %tap, 1;
    bra taps;
store:
    mul.wide.u32 %off, %n, {size};
    add.u64 %addr, %dst, %off;
    st.global.{ty} [%addr], %acc;
    add.u32 %n, %n, %stride;
    bra loop;
done:
    ret;
}}
"""


if __name__ == "__main__":
    main()
