"""Device kernels for spectral estimation, cepstra, DCT-I, and frame features."""

import struct


def f32(value: float) -> str:
    return "0f" + format(struct.unpack(">I", struct.pack(">f", float(value)))[0], "08X")


def f64(value: float) -> str:
    return "0d" + format(struct.unpack(">Q", struct.pack(">d", float(value)))[0], "016X")


def lit(ty: str, value: float) -> str:
    return f32(value) if ty == "f32" else f64(value)


def spectra_features() -> str:
    parts = []
    for ty, size in (("f32", 4), ("f64", 8)):
        parts.append(emit(ty, size))
    return "\n".join(parts)


def emit(ty: str, size: int) -> str:
    ctx = Ctx(ty, size)
    kernels = [
        ctx.lomb(),
        ctx.ar_spectrum(),
        ctx.mt_combine(),
        ctx.lag_corr(),
        ctx.yule_levinson(),
        ctx.burg(),
        ctx.covar_solve(),
        ctx.phase_unwrap(),
        ctx.hartley_diff(),
        ctx.goertzel(),
        ctx.dct1(),
        ctx.preemphasis(),
        ctx.lpc_corr(),
        ctx.lpc_pack(),
        ctx.lpc_product(),
        ctx.lpc_lags(),
        ctx.lpc_levinson(),
        ctx.lifter(),
        ctx.lpcc_cepstrum(),
        ctx.demean(),
        ctx.frame_variance(),
        ctx.scale_power(),
        ctx.add_into(),
        ctx.finish_spectrum(),
        ctx.frame_gather(),
        ctx.frame_pack(),
        ctx.complex_exp(),
        ctx.square_scale(),
        ctx.phase_diff(),
        ctx.spectrum_map(),
        ctx.nonlinearity(),
        ctx.sum_squares(),
        ctx.scale_norm(),
        ctx.add_epsilon(),
    ]
    return "\n".join(kernels)


class Ctx:
    def __init__(self, ty: str, size: int):
        self.ty = ty
        self.size = size
        self.suffix = ty
        self.zero = lit(ty, 0.0)
        self.one = lit(ty, 1.0)
        self.half = lit(ty, 0.5)
        self.two = lit(ty, 2.0)
        self.pi = "0f40490FDB" if ty == "f32" else "0d400921FB54442D18"
        self.halfpi = "0f3FC90FDB" if ty == "f32" else "0d3FF921FB54442D18"
        self.twopi = "0f40C90FDB" if ty == "f32" else "0d401921FB54442D18"

    def name(self, stem: str) -> str:
        return f"{stem}_{self.suffix}"

    def math_regs(self) -> str:
        ty = self.ty
        if ty == "f32":
            return """
    .reg .pred %fhi, %flo, %lsub, %lbig, %anegx, %anegy, %azero, %aswap, %ax0, %ay0;
    .reg .pred %esmall, %ebig, %eneg;
    .reg .b32 %lb, %le, %lm, %ebits, %xb, %yb, %signb;
    .reg .s32 %lk, %ei, %eb;
    .reg .f32 %fy, %fn, %fy2, %fs, %ft, %angf;
    .reg .f32 %lv, %lf, %lz, %lden, %lz2, %lp, %lke, %lsrc;
    .reg .f32 %ev, %enr, %ef, %eu, %ep, %epow, %eres;
    .reg .f32 %ayv, %axv, %aax, %aay, %anum, %aden, %az, %az2, %apoly, %aang, %acomp;
    .reg .f32 %sarg, %sres, %carg, %cres;
    .reg .f32 %lgv, %lgres;
"""
        return """
    .reg .pred %lsub, %lbig, %anegx, %anegy, %azx, %azy, %agt1, %areduce, %abitp, %esmall, %ebig;
    .reg .b32 %lk32, %ei, %eb, %abit, %dkk;
    .reg .b64 %lb, %lexp, %lm, %ewide, %dbits, %dmant, %dexpb;
    .reg .s32 %lk, %dks;
    .reg .f64 %lv, %lf, %ls, %linv, %le, %lneg, %lsrc, %lone;
    .reg .f64 %ev, %enr, %ef, %eu, %ep, %epow, %eres, %eln;
    .reg .f64 %ayv, %axv, %az, %aextra, %apoly, %ap2, %aterm, %aabsy, %aabsx, %aone;
    .reg .f64 %sarg, %sres, %carg, %cres, %sd, %sdarg;
    .reg .f64 %lgv, %lgres;
"""

    def index_regs(self) -> str:
        return """
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx;
    .reg .b64 %addr, %off;
"""

    def keep(self, reg: str) -> str:
        if self.ty == "f32":
            return f"""
    mov.b32 %bits, {reg};
    mov.b32 {reg}, %bits;"""
        return f"""
    mov.b64 %widebits, {reg};
    mov.b64 {reg}, %widebits;"""

    def address_regs(self) -> str:
        return """
    .reg .b64 %addr, %off;
"""

    def start_index(self) -> str:
        return """
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
"""

    def load(self, dst: str, base: str, index: str) -> str:
        return f"""
    mul.wide.u32 %off, {index}, {self.size};
    add.u64 %addr, {base}, %off;
    ld.global.{self.ty} {dst}, [%addr];
"""

    def store(self, base: str, index: str, value: str) -> str:
        return f"""
    mul.wide.u32 %off, {index}, {self.size};
    add.u64 %addr, {base}, %off;
    st.global.{self.ty} [%addr], {value};
"""

    def sin_of(self, dst: str, angle: str) -> str:
        if self.ty == "f32":
            return f"""
    mov.f32 %angf, {angle};
    mov.f32 %fy, %angf;
    div.rn.f32 %fn, %fy, 0f40C90FDB;
    cvt.rni.f32.f32 %fn, %fn;
    fma.rn.f32 %fy, %fn, 0fC0C90FDB, %fy;
    setp.gt.f32 %fhi, %fy, 0f3FC90FDB;
    setp.lt.f32 %flo, %fy, 0fBFC90FDB;
    @%fhi sub.f32 %fy, 0f40490FDB, %fy;
    @%flo add.f32 %ft, 0f40490FDB, %fy;
    @%flo neg.f32 %fy, %ft;
    mul.f32 %fy2, %fy, %fy;
    mov.f32 %fs, 0f9A3B0DA1;
    fma.rn.f32 %fs, %fy2, %fs, 0f1EB8DC78;
    fma.rn.f32 %fs, %fy2, %fs, 0fA317A4DA;
    fma.rn.f32 %fs, %fy2, %fs, 0f274A963C;
    fma.rn.f32 %fs, %fy2, %fs, 0fAB573F9F;
    fma.rn.f32 %fs, %fy2, %fs, 0f2F309231;
    fma.rn.f32 %fs, %fy2, %fs, 0fB2D7322B;
    fma.rn.f32 %fs, %fy2, %fs, 0f3638EF1D;
    fma.rn.f32 %fs, %fy2, %fs, 0fB9500D01;
    fma.rn.f32 %fs, %fy2, %fs, 0f3C088889;
    fma.rn.f32 %fs, %fy2, %fs, 0fBE2AAAAB;
    fma.rn.f32 %fs, %fy2, %fs, 0f3F800000;
    mul.f32 {dst}, %fs, %fy;
"""
        return f"""
    mov.f64 %sdarg, {angle};
    call (%sd), dsin, (%sdarg);
    mov.f64 {dst}, %sd;
"""

    def cos_of(self, dst: str, angle: str) -> str:
        return f"""
    add.{self.ty} %carg, {angle}, {self.halfpi};
{self.sin_of(dst, "%carg")}
"""

    def log_of(self, dst: str, src: str, tag: str = "lg") -> str:
        if self.ty == "f32":
            return f"""
    mov.f32 %lsrc, {src};
    mov.b32 %lb, %lsrc;
    shr.u32 %le, %lb, 23;
    and.b32 %le, %le, 255;
    setp.eq.u32 %lsub, %le, 0;
    @%lsub mul.f32 %lsrc, %lsrc, {f32(8388608.0)};
    @%lsub mov.b32 %lb, %lsrc;
    @%lsub shr.u32 %le, %lb, 23;
    @%lsub and.b32 %le, %le, 255;
    @%lsub sub.s32 %le, %le, 23;
    and.b32 %lm, %lb, 0x7fffff;
    or.b32 %lm, %lm, 0x3f800000;
    mov.b32 %lf, %lm;
    sub.s32 %lk, %le, 127;
    setp.gt.f32 %lbig, %lf, {f32(1.41421356237)};
    @%lbig mul.f32 %lf, %lf, {f32(0.5)};
    @%lbig add.s32 %lk, %lk, 1;
    sub.f32 %lz, %lf, {f32(1.0)};
    add.f32 %lden, %lf, {f32(1.0)};
    div.rn.f32 %lz, %lz, %lden;
    mul.f32 %lz2, %lz, %lz;
    mov.f32 %lp, {f32(1.0 / 21.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 19.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 17.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 15.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 13.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 11.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 9.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 7.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 5.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0 / 3.0)};
    fma.rn.f32 %lp, %lp, %lz2, {f32(1.0)};
    mul.f32 %lp, %lp, %lz;
    add.f32 %lp, %lp, %lp;
    cvt.rn.f32.s32 %lke, %lk;
    fma.rn.f32 {dst}, %lke, {f32(0.6931471805599453)}, %lp;
"""
        return f"""
    mov.f64 %lsrc, {src};
    mov.f64 %lone, {f64(1.0)};
    mov.b64 %lb, %lsrc;
    shr.b64 %lexp, %lb, 52;
    and.b64 %lexp, %lexp, 0x7ff;
    cvt.u32.u64 %lk32, %lexp;
    setp.eq.u32 %lsub, %lk32, 0;
    @%lsub mul.f64 %lsrc, %lsrc, {f64(2.0 ** 54)};
    @%lsub mov.b64 %lb, %lsrc;
    @%lsub shr.b64 %lexp, %lb, 52;
    @%lsub and.b64 %lexp, %lexp, 0x7ff;
    @%lsub cvt.u32.u64 %lk32, %lexp;
    @%lsub sub.s32 %lk32, %lk32, 54;
    and.b64 %lm, %lb, 0x000fffffffffffff;
    or.b64 %lm, %lm, 0x3ff0000000000000;
    mov.b64 %lf, %lm;
    sub.s32 %lk, %lk32, 1023;
    setp.gt.f64 %lbig, %lf, {f64(1.4142135623730951)};
    @%lbig mul.f64 %lf, %lf, {f64(0.5)};
    @%lbig add.s32 %lk, %lk, 1;
    sub.f64 %lv, %lf, %lone;
    neg.f64 %lneg, %lv;
    mov.f64 %ls, {f64(0.05)};
    mov.u32 %dkk, 39;
logseries_{tag}:
    cvt.rn.f64.u32 %le, %dkk;
    div.rn.f64 %linv, %lone, %le;
    fma.rn.f64 %ls, %ls, %lneg, %linv;
    sub.u32 %dkk, %dkk, 1;
    setp.ge.u32 %lbig, %dkk, 1;
    @%lbig bra logseries_{tag};
    mul.f64 %ls, %ls, %lv;
    cvt.rn.f64.s32 %le, %lk;
    fma.rn.f64 {dst}, %le, {f64(0.6931471805599453)}, %ls;
"""

    def exp_of(self, dst: str, src: str) -> str:
        ty = self.ty
        if ty == "f32":
            return f"""
    mov.f32 %ev, {src};
    mul.f32 %enr, %ev, {f32(1.4426950408889634)};
    cvt.rni.f32.f32 %ef, %enr;
    cvt.rni.s32.f32 %ei, %ef;
    sub.f32 %ef, %enr, %ef;
    mul.f32 %eu, %ef, {f32(0.6931471805599453)};
    mov.f32 %ep, {f32(1.0 / 3628800.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0 / 362880.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0 / 40320.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0 / 5040.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0 / 720.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0 / 120.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0 / 24.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0 / 6.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(0.5)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0)};
    fma.rn.f32 %ep, %ep, %eu, {f32(1.0)};
    add.s32 %eb, %ei, 127;
    setp.gt.s32 %ebig, %eb, 254;
    setp.lt.s32 %esmall, %eb, 1;
    max.s32 %eb, %eb, 1;
    min.s32 %eb, %eb, 254;
    shl.b32 %ebits, %eb, 23;
    mov.b32 %epow, %ebits;
    mul.f32 {dst}, %ep, %epow;
    @%ebig mov.f32 {dst}, 0f7F800000;
    @%esmall mov.f32 {dst}, {f32(0.0)};
"""
        return f"""
    mov.f64 %ev, {src};
    div.rn.f64 %enr, %ev, {f64(0.6931471805599453)};
    cvt.rni.f64.f64 %ef, %enr;
    cvt.rni.s32.f64 %ei, %ef;
    sub.f64 %ef, %enr, %ef;
    mul.f64 %eu, %ef, {f64(0.6931471805599453)};
    mov.f64 %ep, {f64(1.0 / 20922789888000.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 1307674368000.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 87178291200.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 6227020800.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 479001600.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 39916800.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 3628800.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 362880.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 40320.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 5040.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 720.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 120.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 24.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0 / 6.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(0.5)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0)};
    fma.rn.f64 %ep, %ep, %eu, {f64(1.0)};
    add.s32 %eb, %ei, 1023;
    setp.gt.s32 %ebig, %eb, 2046;
    setp.lt.s32 %esmall, %eb, 1;
    max.s32 %eb, %eb, 1;
    min.s32 %eb, %eb, 2046;
    cvt.s64.s32 %ewide, %eb;
    shl.b64 %ewide, %ewide, 52;
    mov.b64 %epow, %ewide;
    mul.f64 {dst}, %ep, %epow;
    @%ebig mov.f64 {dst}, 0d7FF0000000000000;
    @%esmall mov.f64 {dst}, {f64(0.0)};
"""

    def atan2_of(self, dst: str, y: str, x: str, tag: str) -> str:
        if self.ty == "f32":
            return f"""
    mov.f32 %ayv, {y};
    mov.f32 %axv, {x};
    abs.f32 %aax, %axv;
    abs.f32 %aay, %ayv;
    mov.b32 %xb, %axv;
    mov.b32 %yb, %ayv;
    and.b32 %signb, %xb, 0x80000000;
    setp.ne.u32 %anegx, %signb, 0;
    and.b32 %signb, %yb, 0x80000000;
    setp.ne.u32 %anegy, %signb, 0;
    setp.eq.f32 %ax0, %aax, {f32(0.0)};
    setp.eq.f32 %ay0, %aay, {f32(0.0)};
    and.pred %azero, %ax0, %ay0;
    @%azero bra atan0_{tag};
    setp.gt.f32 %aswap, %aay, %aax;
    selp.f32 %anum, %aax, %aay, %aswap;
    selp.f32 %aden, %aay, %aax, %aswap;
    div.rn.f32 %az, %anum, %aden;
    mul.f32 %az2, %az, %az;
    mov.f32 %apoly, 0fBC400A47;
    fma.rn.f32 %apoly, %apoly, %az2, 0f3D57AB02;
    fma.rn.f32 %apoly, %apoly, %az2, 0fBDEE745B;
    fma.rn.f32 %apoly, %apoly, %az2, 0f3E463042;
    fma.rn.f32 %apoly, %apoly, %az2, 0fBEAA4DA0;
    fma.rn.f32 %apoly, %apoly, %az2, 0f3F7FFE82;
    mul.f32 %aang, %az, %apoly;
    sub.f32 %acomp, 0f3FC90FDB, %aang;
    selp.f32 %aang, %acomp, %aang, %aswap;
    @%anegx sub.f32 %aang, 0f40490FDB, %aang;
    @%anegy neg.f32 %aang, %aang;
    bra atan1_{tag};
atan0_{tag}:
    mov.f32 %aang, {f32(0.0)};
    @%anegx mov.f32 %aang, 0f40490FDB;
    @%anegy neg.f32 %aang, %aang;
atan1_{tag}:
    mov.f32 {dst}, %aang;
"""
        return f"""
    mov.f64 %ayv, {y};
    mov.f64 %axv, {x};
    mov.f64 %aone, {f64(1.0)};
    abs.f64 %aabsy, %ayv;
    abs.f64 %aabsx, %axv;
    setp.eq.f64 %azx, %aabsx, {f64(0.0)};
    setp.eq.f64 %azy, %aabsy, {f64(0.0)};
    mov.f64 %apoly, {f64(0.0)};
    @%azx mov.f64 %apoly, {f64(1.5707963267948966)};
    and.pred %abitp, %azx, %azy;
    @%abitp mov.f64 %apoly, {f64(0.0)};
    @%azx bra atanq_{tag};
    div.rn.f64 %az, %aabsy, %aabsx;
    mov.f64 %aextra, {f64(0.0)};
    setp.gt.f64 %agt1, %az, %aone;
    @%agt1 div.rn.f64 %az, %aone, %az;
    @%agt1 mov.f64 %aextra, {f64(1.5707963267948966)};
    setp.gt.f64 %areduce, %az, {f64(0.2679491924311227)};
    @%areduce mul.f64 %apoly, %az, {f64(1.7320508075688772)};
    @%areduce sub.f64 %apoly, %apoly, %aone;
    @%areduce add.f64 %aterm, %az, {f64(1.7320508075688772)};
    @%areduce div.rn.f64 %az, %apoly, %aterm;
    @%areduce add.f64 %aextra, %aextra, {f64(0.5235987755982988)};
    and.pred %abitp, %agt1, %areduce;
    @%abitp sub.f64 %aextra, %aextra, {f64(0.5235987755982988)};
    @%abitp sub.f64 %aextra, %aextra, {f64(0.5235987755982988)};
    mov.f64 %apoly, %az;
    mov.f64 %ap2, %az;
    mul.f64 %ap2, %ap2, %az;
    mov.u32 %abit, 1;
    mov.f64 %aterm, %az;
atans_{tag}:
    add.u32 %abit, %abit, 2;
    mul.f64 %aterm, %aterm, %ap2;
    cvt.rn.f64.u32 %aabsy, %abit;
    div.rn.f64 %aabsy, %aterm, %aabsy;
    and.b32 %lk32, %abit, 2;
    setp.eq.u32 %abitp, %lk32, 2;
    @%abitp sub.f64 %apoly, %apoly, %aabsy;
    @!%abitp add.f64 %apoly, %apoly, %aabsy;
    setp.lt.u32 %abitp, %abit, 41;
    @%abitp bra atans_{tag};
    @%agt1 sub.f64 %apoly, %aextra, %apoly;
    @!%agt1 add.f64 %apoly, %aextra, %apoly;
atanq_{tag}:
    setp.lt.f64 %anegx, %axv, {f64(0.0)};
    setp.lt.f64 %anegy, %ayv, {f64(0.0)};
    @%anegx sub.f64 %aabsx, {f64(3.141592653589793)}, %apoly;
    @%anegx mov.f64 %apoly, %aabsx;
    @%anegy neg.f64 %apoly, %apoly;
    mov.f64 {dst}, %apoly;
"""

    def lomb(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lomb_scargle")}(
    .param .u64 times, .param .u64 samples, .param .u64 freqs, .param .u64 dst,
    .param .u32 count, .param .u32 freqCount, .param .u32 normalize, .param .{ty} energy)
{{
    .reg .pred %done, %empty, %norm, %jdone;
    .reg .b32 %j, %count, %freqCount, %normalize, %idx;
    .reg .b64 %times, %samples, %freqs, %dst;
    .reg .{ty} %energy, %freq, %xc, %xs, %cc, %ss, %cs, %tv, %yv, %ang, %cosine, %sine;
    .reg .{ty} %tau, %ct, %st, %ct2, %st2, %cst, %pc, %ps, %den, %acc, %tmp, %twof;
    .reg .{ty} %atanv, %value;
{self.index_regs()}
{self.math_regs()}
    ld.param.u64 %times, [times];
    ld.param.u64 %samples, [samples];
    ld.param.u64 %freqs, [freqs];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %count, [count];
    ld.param.u32 %freqCount, [freqCount];
    ld.param.u32 %normalize, [normalize];
    ld.param.{ty} %energy, [energy];
{self.start_index()}
lombloop:
    setp.ge.u32 %p, %i, %freqCount;
    @%p bra lombdone;
    setp.eq.u32 %empty, %count, 0;
    @%empty bra lombzero;
    mov.u32 %idx, %i;
{self.load("%freq", "%freqs", "%idx")}
    mov.{ty} %xc, {self.zero};
    mov.{ty} %xs, {self.zero};
    mov.{ty} %cc, {self.zero};
    mov.{ty} %ss, {self.zero};
    mov.{ty} %cs, {self.zero};
    mov.u32 %j, 0;
lombj:
    setp.ge.u32 %jdone, %j, %count;
    @%jdone bra lombcalc;
    mov.u32 %idx, %j;
{self.load("%tv", "%times", "%idx")}
{self.load("%yv", "%samples", "%idx")}
    mul.{ty} %ang, %freq, %tv;
{self.cos_of("%cosine", "%ang")}
{self.sin_of("%sine", "%ang")}
    fma.rn.{ty} %xc, %yv, %cosine, %xc;
    fma.rn.{ty} %xs, %yv, %sine, %xs;
    fma.rn.{ty} %cc, %cosine, %cosine, %cc;
    fma.rn.{ty} %ss, %sine, %sine, %ss;
    fma.rn.{ty} %cs, %cosine, %sine, %cs;
    add.u32 %j, %j, 1;
    bra lombj;
lombcalc:
    add.{ty} %tmp, %cs, %cs;
    sub.{ty} %den, %cc, %ss;
{self.atan2_of("%atanv", "%tmp", "%den", "lomb")}
    add.{ty} %twof, %freq, %freq;
    div.rn.{ty} %tau, %atanv, %twof;
    mul.{ty} %ang, %freq, %tau;
{self.cos_of("%ct", "%ang")}
{self.sin_of("%st", "%ang")}
    mul.{ty} %ct2, %ct, %ct;
    mul.{ty} %st2, %st, %st;
    mul.{ty} %cst, %ct, %st;
    add.{ty} %cst, %cst, %cst;
    mul.{ty} %pc, %ct, %xc;
    fma.rn.{ty} %pc, %st, %xs, %pc;
    mul.{ty} %ps, %ct, %xs;
    neg.{ty} %tmp, %st;
    fma.rn.{ty} %ps, %tmp, %xc, %ps;
    mul.{ty} %den, %ct2, %cc;
    fma.rn.{ty} %den, %cst, %cs, %den;
    fma.rn.{ty} %den, %st2, %ss, %den;
    mul.{ty} %acc, %pc, %pc;
    div.rn.{ty} %acc, %acc, %den;
    mul.{ty} %den, %ct2, %ss;
    neg.{ty} %tmp, %cst;
    fma.rn.{ty} %den, %tmp, %cs, %den;
    fma.rn.{ty} %den, %st2, %cc, %den;
    mul.{ty} %tmp, %ps, %ps;
    div.rn.{ty} %tmp, %tmp, %den;
    add.{ty} %acc, %acc, %tmp;
    mul.{ty} %value, %acc, {self.half};
    setp.ne.u32 %norm, %normalize, 0;
    @%norm div.rn.{ty} %tmp, {self.two}, %energy;
    @%norm mul.{ty} %value, %value, %tmp;
    mov.u32 %idx, %i;
{self.store("%dst", "%idx", "%value")}
    add.u32 %i, %i, %stride;
    bra lombloop;
lombzero:
    mov.u32 %idx, %i;
    mov.{ty} %value, {self.zero};
{self.store("%dst", "%idx", "%value")}
    add.u32 %i, %i, %stride;
    bra lombloop;
lombdone:
    ret;
}}
"""

    def ar_spectrum(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("ar_spectrum")}(
    .param .u64 coeff, .param .u64 sigma, .param .u64 dst,
    .param .u32 coeffCount, .param .u32 fftSize, .param .u32 bins, .param .u32 samplingRate)
{{
    .reg .pred %jdone, %low, %rate, %dbl, %notlast, %inner;
    .reg .b32 %j, %coeffCount, %fftSize, %bins, %samplingRate, %idx, %last;
    .reg .b64 %coeff, %sigma, %dst;
    .reg .{ty} %omega, %binf, %fftf, %ang, %real, %imag, %cv, %cosine, %sine, %power, %sig, %ratev, %lagf, %prod;
    .reg .f64 %arang, %arsin, %arcos;
    .reg .b32 %bits;
    .reg .b64 %widebits;
{self.index_regs()}
{self.math_regs()}
    ld.param.u64 %coeff, [coeff];
    ld.param.u64 %sigma, [sigma];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %coeffCount, [coeffCount];
    ld.param.u32 %fftSize, [fftSize];
    ld.param.u32 %bins, [bins];
    ld.param.u32 %samplingRate, [samplingRate];
{self.start_index()}
arloop:
    setp.ge.u32 %p, %i, %bins;
    @%p bra ardone;
    cvt.rn.{ty}.u32 %binf, %i;
    cvt.rn.{ty}.u32 %fftf, %fftSize;
    mul.{ty} %omega, {self.two}, {self.pi};
    mul.{ty} %omega, %omega, %binf;
    div.rn.{ty} %omega, %omega, %fftf;
    mov.{ty} %real, {self.zero};
    mov.{ty} %imag, {self.zero};
    mov.u32 %j, 0;
arj:
    setp.ge.u32 %jdone, %j, %coeffCount;
    @%jdone bra arpow;
    mov.u32 %idx, %j;
{self.load("%cv", "%coeff", "%idx")}
    cvt.rn.{ty}.u32 %lagf, %j;
    mul.{ty} %ang, %omega, %lagf;
{self.ar_trig()}
    mul.rn.{ty} %prod, %cv, %cosine;
    {self.keep("%prod")}
    add.{ty} %real, %real, %prod;
    mul.rn.{ty} %prod, %cv, %sine;
    {self.keep("%prod")}
    sub.{ty} %imag, %imag, %prod;
    add.u32 %j, %j, 1;
    bra arj;
arpow:
    mul.rn.{ty} %power, %real, %real;
    mul.rn.{ty} %prod, %imag, %imag;
    {self.keep("%prod")}
    add.{ty} %power, %power, %prod;
    setp.lt.{ty} %low, %power, {lit(ty, 1e-18)};
    @%low mov.{ty} %power, {lit(ty, 1e-18)};
    mov.u32 %idx, 0;
{self.load("%sig", "%sigma", "%idx")}
    div.rn.{ty} %power, %sig, %power;
    setp.gt.u32 %rate, %samplingRate, 0;
    @%rate cvt.rn.{ty}.u32 %ratev, %samplingRate;
    @%rate div.rn.{ty} %power, %power, %ratev;
    setp.gt.u32 %dbl, %i, 0;
    sub.u32 %last, %bins, 1;
    setp.lt.u32 %notlast, %i, %last;
    and.pred %inner, %dbl, %notlast;
    @%inner mul.{ty} %power, %power, {self.two};
    mov.u32 %idx, %i;
{self.store("%dst", "%idx", "%power")}
    add.u32 %i, %i, %stride;
    bra arloop;
ardone:
    ret;
}}
"""

    def mt_combine(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("mt_combine")}(
    .param .u64 power, .param .u64 lambdas, .param .u64 variance, .param .u64 dst,
    .param .u32 tapers, .param .u32 bins)
{{
    .reg .pred %tdone, %idone, %raise, %pos;
    .reg .b32 %t, %it, %tapers, %bins, %idx, %base;
    .reg .b64 %power, %lambdas, %variance, %dst;
    .reg .{ty} %sum, %spec, %count, %var, %lam, %cur, %w, %num, %den, %pv, %ww, %onev;
{self.index_regs()}
    ld.param.u64 %power, [power];
    ld.param.u64 %lambdas, [lambdas];
    ld.param.u64 %variance, [variance];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %tapers, [tapers];
    ld.param.u32 %bins, [bins];
{self.start_index()}
mtloop:
    setp.ge.u32 %p, %i, %bins;
    @%p bra mtdone;
    mov.{ty} %sum, {self.zero};
    mov.u32 %t, 0;
mtsum:
    setp.ge.u32 %tdone, %t, %tapers;
    @%tdone bra mtavg;
    mul.lo.u32 %base, %t, %bins;
    add.u32 %idx, %base, %i;
{self.load("%pv", "%power", "%idx")}
    add.{ty} %sum, %sum, %pv;
    add.u32 %t, %t, 1;
    bra mtsum;
mtavg:
    cvt.rn.{ty}.u32 %count, %tapers;
    div.rn.{ty} %spec, %sum, %count;
    mov.u32 %idx, 0;
{self.load("%var", "%variance", "%idx")}
    mov.u32 %it, 0;
mtiter:
    setp.ge.u32 %idone, %it, 6;
    @%idone bra mtstore;
    mov.{ty} %num, {self.zero};
    mov.{ty} %den, {self.zero};
    mov.u32 %t, 0;
mtt:
    setp.ge.u32 %tdone, %t, %tapers;
    @%tdone bra mtnext;
    mov.u32 %idx, %t;
{self.load("%lam", "%lambdas", "%idx")}
    mov.{ty} %cur, %spec;
    setp.le.{ty} %raise, %cur, {lit(ty, 1e-18)};
    @%raise mov.{ty} %cur, {lit(ty, 1e-18)};
    mul.{ty} %w, %lam, %cur;
    sub.{ty} %onev, {self.one}, %lam;
    mul.{ty} %onev, %onev, %var;
    add.{ty} %onev, %w, %onev;
    div.rn.{ty} %w, %w, %onev;
    mul.{ty} %ww, %w, %w;
    mul.lo.u32 %base, %t, %bins;
    add.u32 %idx, %base, %i;
{self.load("%pv", "%power", "%idx")}
    fma.rn.{ty} %num, %ww, %pv, %num;
    add.{ty} %den, %den, %ww;
    add.u32 %t, %t, 1;
    bra mtt;
mtnext:
    setp.gt.{ty} %pos, %den, {self.zero};
    @%pos div.rn.{ty} %spec, %num, %den;
    add.u32 %it, %it, 1;
    bra mtiter;
mtstore:
    mov.u32 %idx, %i;
{self.store("%dst", "%idx", "%spec")}
    add.u32 %i, %i, %stride;
    bra mtloop;
mtdone:
    ret;
}}
"""

    def lag_corr(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lag_corr")}(
    .param .u64 samples, .param .u64 corr, .param .u32 length, .param .u32 order)
{{
    .reg .pred %jdone;
    .reg .b32 %j, %length, %order, %count, %idx, %idx2, %lags;
    .reg .b64 %samples, %corr;
    .reg .{ty} %sum, %a, %b, %lenf;
{self.index_regs()}
    ld.param.u64 %samples, [samples];
    ld.param.u64 %corr, [corr];
    ld.param.u32 %length, [length];
    ld.param.u32 %order, [order];
    add.u32 %lags, %order, 1;
{self.start_index()}
lagloop:
    setp.ge.u32 %p, %i, %lags;
    @%p bra lagdone;
    sub.u32 %count, %length, %i;
    mov.{ty} %sum, {self.zero};
    mov.u32 %j, 0;
lagj:
    setp.ge.u32 %jdone, %j, %count;
    @%jdone bra lagstore;
    mov.u32 %idx, %j;
{self.load("%a", "%samples", "%idx")}
    add.u32 %idx2, %j, %i;
{self.load("%b", "%samples", "%idx2")}
    fma.rn.{ty} %sum, %a, %b, %sum;
    add.u32 %j, %j, 1;
    bra lagj;
lagstore:
    cvt.rn.{ty}.u32 %lenf, %length;
    div.rn.{ty} %sum, %sum, %lenf;
    mov.u32 %idx, %i;
{self.store("%corr", "%idx", "%sum")}
    add.u32 %i, %i, %stride;
    bra lagloop;
lagdone:
    ret;
}}
"""

    def yule_levinson(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("yule_levinson")}(
    .param .u64 corr, .param .u64 coeff, .param .u64 scratch, .param .u64 sigma, .param .u32 order)
{{
    .reg .pred %zero, %jdone, %idone, %pos, %copyDone;
    .reg .b32 %order, %i, %j, %idx, %idx2, %lim;
    .reg .b64 %corr, %coeff, %scratch, %sigma;
    .reg .b64 %addr, %off;
    .reg .{ty} %error, %refl, %cv, %av, %tmp, %onev, %prod;
    ld.param.u64 %corr, [corr];
    ld.param.u64 %coeff, [coeff];
    ld.param.u64 %scratch, [scratch];
    ld.param.u64 %sigma, [sigma];
    ld.param.u32 %order, [order];
    mov.u32 %idx, 0;
    mov.{ty} %onev, {self.one};
{self.store("%coeff", "%idx", "%onev")}
    mov.u32 %j, 1;
yulezero:
    setp.gt.u32 %jdone, %j, %order;
    @%jdone bra yulestart;
    mov.u32 %idx, %j;
    mov.{ty} %tmp, {self.zero};
{self.store("%coeff", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra yulezero;
yulestart:
    mov.u32 %idx, 0;
{self.load("%error", "%corr", "%idx")}
    setp.le.{ty} %zero, %error, {self.zero};
    @%zero bra yulezeroerr;
    mov.u32 %i, 1;
yulei:
    setp.gt.u32 %idone, %i, %order;
    @%idone bra yulefinish;
    mov.{ty} %refl, {self.zero};
    mov.u32 %j, 0;
yulej:
    setp.ge.u32 %jdone, %j, %i;
    @%jdone bra yuleref;
    mov.u32 %idx, %j;
{self.load("%av", "%coeff", "%idx")}
    sub.u32 %idx2, %i, %j;
{self.load("%cv", "%corr", "%idx2")}
    mul.{ty} %prod, %av, %cv;
    sub.{ty} %refl, %refl, %prod;
    add.u32 %j, %j, 1;
    bra yulej;
yuleref:
    div.rn.{ty} %refl, %refl, %error;
    mov.u32 %idx, 0;
{self.store("%scratch", "%idx", "%onev")}
    mov.u32 %j, 1;
yuleupd:
    setp.ge.u32 %jdone, %j, %i;
    @%jdone bra yuleput;
    mov.u32 %idx, %j;
{self.load("%av", "%coeff", "%idx")}
    sub.u32 %idx2, %i, %j;
{self.load("%cv", "%coeff", "%idx2")}
    fma.rn.{ty} %tmp, %refl, %cv, %av;
    mov.u32 %idx, %j;
{self.store("%scratch", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra yuleupd;
yuleput:
    mov.u32 %idx, %i;
{self.store("%scratch", "%idx", "%refl")}
    mov.u32 %j, 0;
    add.u32 %lim, %i, 1;
yulecopy:
    setp.ge.u32 %copyDone, %j, %lim;
    @%copyDone bra yuleerr;
    mov.u32 %idx, %j;
{self.load("%tmp", "%scratch", "%idx")}
{self.store("%coeff", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra yulecopy;
yuleerr:
    mul.{ty} %prod, %refl, %refl;
    sub.{ty} %prod, {self.one}, %prod;
    mul.{ty} %error, %error, %prod;
    add.u32 %i, %i, 1;
    bra yulei;
yulefinish:
    setp.gt.{ty} %pos, %error, {self.zero};
    @!%pos mov.{ty} %error, {self.zero};
    mov.u32 %idx, 0;
{self.store("%sigma", "%idx", "%error")}
    ret;
yulezeroerr:
    mov.{ty} %error, {self.zero};
    mov.u32 %idx, 0;
{self.store("%sigma", "%idx", "%error")}
    ret;
}}
"""

    def burg(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("burg")}(
    .param .u64 samples, .param .u64 forward, .param .u64 backward, .param .u64 coeff,
    .param .u64 scratch, .param .u64 sigma, .param .u32 length, .param .u32 order)
{{
    .reg .pred %jdone, %sdone, %hi, %lo, %zeroDen, %pos, %tdown;
    .reg .b32 %length, %order, %j, %stage, %count, %idx, %idx2, %t, %lim;
    .reg .b64 %samples, %forward, %backward, %coeff, %scratch, %sigma;
    .reg .b64 %addr, %off;
    .reg .{ty} %power, %v, %num, %den, %denb, %refl, %av, %tmp, %nf, %nb, %fv, %bv, %lenf, %prod;
    .reg .b32 %bits;
    .reg .b64 %widebits;
    ld.param.u64 %samples, [samples];
    ld.param.u64 %forward, [forward];
    ld.param.u64 %backward, [backward];
    ld.param.u64 %coeff, [coeff];
    ld.param.u64 %scratch, [scratch];
    ld.param.u64 %sigma, [sigma];
    ld.param.u32 %length, [length];
    ld.param.u32 %order, [order];
    mov.{ty} %power, {self.zero};
    mov.u32 %j, 0;
burgcopy:
    setp.ge.u32 %jdone, %j, %length;
    @%jdone bra burginit;
    mov.u32 %idx, %j;
{self.load("%v", "%samples", "%idx")}
{self.store("%forward", "%idx", "%v")}
{self.store("%backward", "%idx", "%v")}
    mul.rn.{ty} %prod, %v, %v;
    {self.keep("%prod")}
    add.{ty} %power, %power, %prod;
    add.u32 %j, %j, 1;
    bra burgcopy;
burginit:
    cvt.rn.{ty}.u32 %lenf, %length;
    div.rn.{ty} %power, %power, %lenf;
    mov.u32 %idx, 0;
    mov.{ty} %tmp, {self.one};
{self.store("%coeff", "%idx", "%tmp")}
    mov.u32 %j, 1;
burgzero:
    setp.gt.u32 %jdone, %j, %order;
    @%jdone bra burgstage0;
    mov.u32 %idx, %j;
    mov.{ty} %tmp, {self.zero};
{self.store("%coeff", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra burgzero;
burgstage0:
    mov.u32 %stage, 1;
burgstage:
    setp.gt.u32 %sdone, %stage, %order;
    @%sdone bra burgfinish;
    sub.u32 %count, %length, %stage;
    mov.{ty} %num, {self.zero};
    mov.{ty} %den, {self.zero};
    mov.{ty} %denb, {self.zero};
    mov.u32 %j, 0;
burgdot:
    setp.ge.u32 %jdone, %j, %count;
    @%jdone bra burgrefl;
    add.u32 %idx, %stage, %j;
{self.load("%fv", "%forward", "%idx")}
    add.u32 %idx2, %stage, %j;
    sub.u32 %idx2, %idx2, 1;
{self.load("%bv", "%backward", "%idx2")}
    mul.rn.{ty} %prod, %fv, %bv;
    {self.keep("%prod")}
    add.{ty} %num, %num, %prod;
    mul.rn.{ty} %prod, %fv, %fv;
    {self.keep("%prod")}
    add.{ty} %den, %den, %prod;
    mul.rn.{ty} %prod, %bv, %bv;
    {self.keep("%prod")}
    add.{ty} %denb, %denb, %prod;
    add.u32 %j, %j, 1;
    bra burgdot;
burgrefl:
    add.{ty} %den, %den, %denb;
    setp.eq.{ty} %zeroDen, %den, {self.zero};
    @%zeroDen bra burgzeroRef;
    mul.{ty} %refl, {self.two}, %num;
    neg.{ty} %refl, %refl;
    div.rn.{ty} %refl, %refl, %den;
    bra burgclamp;
burgzeroRef:
    mov.{ty} %refl, {self.zero};
burgclamp:
    setp.gt.{ty} %hi, %refl, {lit(ty, 0.999)};
    @%hi mov.{ty} %refl, {lit(ty, 0.999)};
    setp.lt.{ty} %lo, %refl, {lit(ty, -0.999)};
    @%lo mov.{ty} %refl, {lit(ty, -0.999)};
    mov.u32 %idx, 0;
    mov.{ty} %tmp, {self.one};
{self.store("%scratch", "%idx", "%tmp")}
    mov.u32 %j, 1;
burgupd:
    setp.ge.u32 %jdone, %j, %stage;
    @%jdone bra burgput;
    mov.u32 %idx, %j;
{self.load("%av", "%coeff", "%idx")}
    sub.u32 %idx2, %stage, %j;
{self.load("%tmp", "%coeff", "%idx2")}
    mul.rn.{ty} %tmp, %refl, %tmp;
    {self.keep("%tmp")}
    add.{ty} %tmp, %av, %tmp;
    mov.u32 %idx, %j;
{self.store("%scratch", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra burgupd;
burgput:
    mov.u32 %idx, %stage;
{self.store("%scratch", "%idx", "%refl")}
    sub.u32 %t, %length, 1;
burgt:
    setp.lt.u32 %tdown, %t, %stage;
    @%tdown bra burgpow;
    mov.u32 %idx, %t;
{self.load("%fv", "%forward", "%idx")}
    sub.u32 %idx2, %t, 1;
{self.load("%bv", "%backward", "%idx2")}
    mul.rn.{ty} %nf, %refl, %bv;
    {self.keep("%nf")}
    add.{ty} %nf, %fv, %nf;
    mul.rn.{ty} %nb, %refl, %fv;
    {self.keep("%nb")}
    add.{ty} %nb, %bv, %nb;
    mov.u32 %idx, %t;
{self.store("%forward", "%idx", "%nf")}
{self.store("%backward", "%idx", "%nb")}
    sub.u32 %t, %t, 1;
    bra burgt;
burgpow:
    mul.rn.{ty} %prod, %refl, %refl;
    {self.keep("%prod")}
    sub.{ty} %prod, {self.one}, %prod;
    mul.rn.{ty} %power, %power, %prod;
    mov.u32 %j, 0;
    add.u32 %lim, %stage, 1;
burgcopyc:
    setp.ge.u32 %jdone, %j, %lim;
    @%jdone bra burgnext;
    mov.u32 %idx, %j;
{self.load("%tmp", "%scratch", "%idx")}
{self.store("%coeff", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra burgcopyc;
burgnext:
    add.u32 %stage, %stage, 1;
    bra burgstage;
burgfinish:
    setp.gt.{ty} %pos, %power, {self.zero};
    @!%pos mov.{ty} %power, {self.zero};
    mov.u32 %idx, 0;
{self.store("%sigma", "%idx", "%power")}
    ret;
}}
"""

    def covar_solve(self) -> str:
        ty = self.ty
        tiny = lit(ty, (1.401298464324817e-45 if ty == "f32" else 4.9406564584124654e-324) * 64.0)
        return f"""
.visible .entry {self.name("covar_solve")}(
    .param .u64 samples, .param .u64 matrix, .param .u64 rhs, .param .u64 coeff,
    .param .u64 status, .param .u64 sigma, .param .u32 length, .param .u32 order)
{{
    .reg .pred %rdone, %cdone, %jdone, %idone, %better, %sing, %swap, %kdone, %back, %posCount;
    .reg .b32 %length, %order, %row, %col, %j, %count, %idx, %idx2, %base, %k, %pivot, %ii;
    .reg .b32 %startA, %startB, %t;
    .reg .b64 %samples, %matrix, %rhs, %coeff, %status, %sigma;
    .reg .b64 %addr, %off;
    .reg .{ty} %sum, %a, %b, %maxv, %absv, %diag, %factor, %tmp, %tmp2, %err, %sse, %cv, %onev;
    .reg .b32 %bits;
    .reg .b64 %widebits;
    ld.param.u64 %samples, [samples];
    ld.param.u64 %matrix, [matrix];
    ld.param.u64 %rhs, [rhs];
    ld.param.u64 %coeff, [coeff];
    ld.param.u64 %status, [status];
    ld.param.u64 %sigma, [sigma];
    ld.param.u32 %length, [length];
    ld.param.u32 %order, [order];
    sub.u32 %count, %length, %order;
    mov.u32 %row, 1;
covrow:
    setp.gt.u32 %rdone, %row, %order;
    @%rdone bra covsolve0;
    mov.u32 %col, 1;
covcol:
    setp.gt.u32 %cdone, %col, %order;
    @%cdone bra covrhs;
    mov.{ty} %sum, {self.zero};
    mov.u32 %j, 0;
    sub.u32 %startA, %order, %row;
    sub.u32 %startB, %order, %col;
covdot:
    setp.ge.u32 %jdone, %j, %count;
    @%jdone bra covdotstore;
    add.u32 %idx, %startA, %j;
{self.load("%a", "%samples", "%idx")}
    add.u32 %idx2, %startB, %j;
{self.load("%b", "%samples", "%idx2")}
    mul.rn.{ty} %tmp, %a, %b;
    {self.keep("%tmp")}
    add.{ty} %sum, %sum, %tmp;
    add.u32 %j, %j, 1;
    bra covdot;
covdotstore:
    sub.u32 %base, %row, 1;
    mul.lo.u32 %base, %base, %order;
    sub.u32 %idx, %col, 1;
    add.u32 %idx, %base, %idx;
{self.store("%matrix", "%idx", "%sum")}
    add.u32 %col, %col, 1;
    bra covcol;
covrhs:
    mov.{ty} %sum, {self.zero};
    mov.u32 %j, 0;
    sub.u32 %startA, %order, %row;
covrhsdot:
    setp.ge.u32 %jdone, %j, %count;
    @%jdone bra covrhsstore;
    add.u32 %idx, %startA, %j;
{self.load("%a", "%samples", "%idx")}
    add.u32 %idx2, %order, %j;
{self.load("%b", "%samples", "%idx2")}
    mul.rn.{ty} %tmp, %a, %b;
    {self.keep("%tmp")}
    add.{ty} %sum, %sum, %tmp;
    add.u32 %j, %j, 1;
    bra covrhsdot;
covrhsstore:
    neg.{ty} %sum, %sum;
    sub.u32 %idx, %row, 1;
{self.store("%rhs", "%idx", "%sum")}
    add.u32 %row, %row, 1;
    bra covrow;
covsolve0:
    mov.u32 %k, 0;
covk:
    setp.ge.u32 %kdone, %k, %order;
    @%kdone bra covback0;
    mov.u32 %pivot, %k;
    mul.lo.u32 %base, %k, %order;
    add.u32 %idx, %base, %k;
{self.load("%maxv", "%matrix", "%idx")}
    abs.{ty} %maxv, %maxv;
    add.u32 %ii, %k, 1;
covpiv:
    setp.ge.u32 %idone, %ii, %order;
    @%idone bra covcheck;
    mul.lo.u32 %base, %ii, %order;
    add.u32 %idx, %base, %k;
{self.load("%absv", "%matrix", "%idx")}
    abs.{ty} %absv, %absv;
    setp.gt.{ty} %better, %absv, %maxv;
    @%better mov.{ty} %maxv, %absv;
    @%better mov.u32 %pivot, %ii;
    add.u32 %ii, %ii, 1;
    bra covpiv;
covcheck:
    setp.lt.{ty} %sing, %maxv, {tiny};
    @%sing bra covsing;
    setp.ne.u32 %swap, %pivot, %k;
    @!%swap bra covdiag;
    mov.u32 %j, %k;
covswap:
    setp.ge.u32 %jdone, %j, %order;
    @%jdone bra covswaprhs;
    mul.lo.u32 %base, %k, %order;
    add.u32 %idx, %base, %j;
{self.load("%tmp", "%matrix", "%idx")}
    mul.lo.u32 %base, %pivot, %order;
    add.u32 %idx2, %base, %j;
{self.load("%tmp2", "%matrix", "%idx2")}
{self.store("%matrix", "%idx2", "%tmp")}
    mul.lo.u32 %base, %k, %order;
    add.u32 %idx, %base, %j;
{self.store("%matrix", "%idx", "%tmp2")}
    add.u32 %j, %j, 1;
    bra covswap;
covswaprhs:
    mov.u32 %idx, %k;
{self.load("%tmp", "%rhs", "%idx")}
    mov.u32 %idx2, %pivot;
{self.load("%tmp2", "%rhs", "%idx2")}
{self.store("%rhs", "%idx2", "%tmp")}
    mov.u32 %idx, %k;
{self.store("%rhs", "%idx", "%tmp2")}
covdiag:
    mul.lo.u32 %base, %k, %order;
    add.u32 %idx, %base, %k;
{self.load("%diag", "%matrix", "%idx")}
    add.u32 %ii, %k, 1;
coveli:
    setp.ge.u32 %idone, %ii, %order;
    @%idone bra covknext;
    mul.lo.u32 %base, %ii, %order;
    add.u32 %idx, %base, %k;
{self.load("%factor", "%matrix", "%idx")}
    div.rn.{ty} %factor, %factor, %diag;
    mov.{ty} %tmp, {self.zero};
{self.store("%matrix", "%idx", "%tmp")}
    add.u32 %j, %k, 1;
covelj:
    setp.ge.u32 %jdone, %j, %order;
    @%jdone bra covelrhs;
    mul.lo.u32 %base, %ii, %order;
    add.u32 %idx, %base, %j;
{self.load("%tmp", "%matrix", "%idx")}
    mul.lo.u32 %base, %k, %order;
    add.u32 %idx2, %base, %j;
{self.load("%tmp2", "%matrix", "%idx2")}
    mul.rn.{ty} %tmp2, %factor, %tmp2;
    {self.keep("%tmp2")}
    sub.{ty} %tmp, %tmp, %tmp2;
    mul.lo.u32 %base, %ii, %order;
    add.u32 %idx, %base, %j;
{self.store("%matrix", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra covelj;
covelrhs:
    mov.u32 %idx, %ii;
{self.load("%tmp", "%rhs", "%idx")}
    mov.u32 %idx2, %k;
{self.load("%tmp2", "%rhs", "%idx2")}
    mul.rn.{ty} %tmp2, %factor, %tmp2;
    {self.keep("%tmp2")}
    sub.{ty} %tmp, %tmp, %tmp2;
    mov.u32 %idx, %ii;
{self.store("%rhs", "%idx", "%tmp")}
    add.u32 %ii, %ii, 1;
    bra coveli;
covknext:
    add.u32 %k, %k, 1;
    bra covk;
covback0:
    mov.u32 %idx, 0;
    mov.{ty} %onev, {self.one};
{self.store("%coeff", "%idx", "%onev")}
    mov.u32 %ii, %order;
covback:
    setp.eq.u32 %back, %ii, 0;
    @%back bra coverr0;
    sub.u32 %ii, %ii, 1;
    mov.u32 %idx, %ii;
{self.load("%sum", "%rhs", "%idx")}
    add.u32 %j, %ii, 1;
covbackj:
    setp.ge.u32 %jdone, %j, %order;
    @%jdone bra covbackdiv;
    mul.lo.u32 %base, %ii, %order;
    add.u32 %idx, %base, %j;
{self.load("%tmp", "%matrix", "%idx")}
    add.u32 %idx2, %j, 1;
{self.load("%tmp2", "%coeff", "%idx2")}
    mul.rn.{ty} %tmp, %tmp, %tmp2;
    {self.keep("%tmp")}
    sub.{ty} %sum, %sum, %tmp;
    add.u32 %j, %j, 1;
    bra covbackj;
covbackdiv:
    mul.lo.u32 %base, %ii, %order;
    add.u32 %idx, %base, %ii;
{self.load("%diag", "%matrix", "%idx")}
    div.rn.{ty} %sum, %sum, %diag;
    add.u32 %idx, %ii, 1;
{self.store("%coeff", "%idx", "%sum")}
    bra covback;
coverr0:
    mov.{ty} %sse, {self.zero};
    mov.u32 %t, %order;
covert:
    setp.ge.u32 %rdone, %t, %length;
    @%rdone bra covsigma;
    mov.u32 %idx, %t;
{self.load("%err", "%samples", "%idx")}
    mov.u32 %j, 1;
coverj:
    setp.gt.u32 %jdone, %j, %order;
    @%jdone bra coveradd;
    mov.u32 %idx, %j;
{self.load("%cv", "%coeff", "%idx")}
    sub.u32 %idx2, %t, %j;
{self.load("%a", "%samples", "%idx2")}
    mul.rn.{ty} %tmp, %cv, %a;
    {self.keep("%tmp")}
    add.{ty} %err, %err, %tmp;
    add.u32 %j, %j, 1;
    bra coverj;
coveradd:
    mul.rn.{ty} %tmp, %err, %err;
    {self.keep("%tmp")}
    add.{ty} %sse, %sse, %tmp;
    add.u32 %t, %t, 1;
    bra covert;
covsigma:
    setp.gt.u32 %posCount, %count, 0;
    @%posCount cvt.rn.{ty}.u32 %tmp, %count;
    @%posCount div.rn.{ty} %sse, %sse, %tmp;
    @!%posCount mov.{ty} %sse, {self.zero};
    mov.u32 %idx, 0;
{self.store("%sigma", "%idx", "%sse")}
    mov.{ty} %tmp, {self.zero};
{self.store("%status", "%idx", "%tmp")}
    ret;
covsing:
    mov.u32 %idx, 0;
    mov.{ty} %tmp, {self.one};
{self.store("%status", "%idx", "%tmp")}
    ret;
}}
"""

    def phase_unwrap(self) -> str:
        ty = self.ty
        eps = "float.Epsilon"
        return f"""
.visible .entry {self.name("phase_unwrap")}(
    .param .u64 real, .param .u64 imag, .param .u64 scratch, .param .u64 delayOut,
    .param .u32 n, .param .{ty} epsilon)
{{
    .reg .pred %jdone, %gt, %lt;
    .reg .b32 %n, %j, %idx, %mid;
    .reg .b64 %real, %imag, %scratch, %delayOut;
    .reg .b64 %addr, %off;
    .reg .{ty} %epsilon, %offset, %prev, %phase, %delta, %re, %im, %unw, %delay, %midf, %mag, %jf, %corr, %tmp;
{self.math_regs()}
    ld.param.u64 %real, [real];
    ld.param.u64 %imag, [imag];
    ld.param.u64 %scratch, [scratch];
    ld.param.u64 %delayOut, [delayOut];
    ld.param.u32 %n, [n];
    ld.param.{ty} %epsilon, [epsilon];
    mov.u32 %idx, 0;
{self.load("%re", "%real", "%idx")}
{self.load("%im", "%imag", "%idx")}
{self.atan2_of("%prev", "%im", "%re", "uw0")}
    mov.{ty} %offset, {self.zero};
    mov.{ty} %unw, {self.zero};
{self.store("%scratch", "%idx", "%unw")}
    mov.u32 %j, 1;
uwloop:
    setp.ge.u32 %jdone, %j, %n;
    @%jdone bra uwdelay;
    mov.u32 %idx, %j;
{self.load("%re", "%real", "%idx")}
{self.load("%im", "%imag", "%idx")}
{self.atan2_of("%phase", "%im", "%re", "uw1")}
    sub.{ty} %delta, %phase, %prev;
    setp.gt.{ty} %gt, %delta, {self.pi};
    @%gt sub.{ty} %offset, %offset, {self.twopi};
    setp.lt.{ty} %lt, %delta, {"0fC0490FDB" if ty == "f32" else "0dC00921FB54442D18"};
    @%lt add.{ty} %offset, %offset, {self.twopi};
    add.{ty} %unw, %phase, %offset;
    mov.u32 %idx, %j;
{self.store("%scratch", "%idx", "%unw")}
    mov.{ty} %prev, %phase;
    add.u32 %j, %j, 1;
    bra uwloop;
uwdelay:
    shr.u32 %mid, %n, 1;
    mov.u32 %idx, %mid;
{self.load("%unw", "%scratch", "%idx")}
    div.rn.{ty} %delay, %unw, {self.pi};
    cvt.rni.{ty}.{ty} %delay, %delay;
    mov.u32 %idx, 0;
{self.store("%delayOut", "%idx", "%delay")}
    cvt.rn.{ty}.u32 %midf, %mid;
    mov.u32 %j, 0;
uwwrite:
    setp.ge.u32 %jdone, %j, %n;
    @%jdone bra uwdone;
    mov.u32 %idx, %j;
{self.load("%unw", "%scratch", "%idx")}
    cvt.rn.{ty}.u32 %jf, %j;
    mul.{ty} %corr, {self.pi}, %delay;
    mul.{ty} %corr, %corr, %jf;
    div.rn.{ty} %corr, %corr, %midf;
    sub.{ty} %unw, %unw, %corr;
{self.load("%re", "%real", "%idx")}
{self.load("%im", "%imag", "%idx")}
    mul.{ty} %mag, %re, %re;
    fma.rn.{ty} %mag, %im, %im, %mag;
    sqrt.rn.{ty} %mag, %mag;
    add.{ty} %mag, %mag, %epsilon;
{self.log_of("%tmp", "%mag", "uwlog")}
    mov.u32 %idx, %j;
{self.store("%real", "%idx", "%tmp")}
{self.store("%imag", "%idx", "%unw")}
    add.u32 %j, %j, 1;
    bra uwwrite;
uwdone:
    ret;
}}
"""

    def hartley_diff(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("hartley_diff")}(
    .param .u64 real, .param .u64 imag, .param .u64 dst, .param .u32 n)
{{
    .reg .b64 %real, %imag, %dst;
    .reg .{ty} %re, %im, %v;
    .reg .b32 %count;
{self.index_regs()}
    ld.param.u64 %real, [real];
    ld.param.u64 %imag, [imag];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %count, [n];
    mov.u32 %n, %count;
{self.start_index()}
hdloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra hddone;
{self.load("%re", "%real", "%i")}
{self.load("%im", "%imag", "%i")}
    sub.{ty} %v, %re, %im;
{self.store("%dst", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra hdloop;
hddone:
    ret;
}}
"""

    def goertzel(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("goertzel")}(
    .param .u64 input, .param .u64 real, .param .u64 imag,
    .param .u32 inputLength, .param .u32 fftSize, .param .u32 bins)
{{
    .reg .pred %jdone, %have;
    .reg .b32 %inputLength, %fftSize, %bins, %j, %idx;
    .reg .b64 %input, %real, %imag;
    .reg .{ty} %kf, %nf, %ang, %f, %s1, %s2, %s, %sample, %cosine, %sine, %rv, %iv;
{self.index_regs()}
{self.math_regs()}
    ld.param.u64 %input, [input];
    ld.param.u64 %real, [real];
    ld.param.u64 %imag, [imag];
    ld.param.u32 %inputLength, [inputLength];
    ld.param.u32 %fftSize, [fftSize];
    ld.param.u32 %bins, [bins];
{self.start_index()}
gzloop:
    setp.ge.u32 %p, %i, %bins;
    @%p bra gzdoue;
    cvt.rn.{ty}.u32 %kf, %i;
    cvt.rn.{ty}.u32 %nf, %fftSize;
    mul.{ty} %ang, {self.twopi}, %kf;
    div.rn.{ty} %ang, %ang, %nf;
{self.cos_of("%cosine", "%ang")}
    add.{ty} %f, %cosine, %cosine;
    mov.{ty} %s1, {self.zero};
    mov.{ty} %s2, {self.zero};
    mov.u32 %j, 0;
gzj:
    setp.ge.u32 %jdone, %j, %fftSize;
    @%jdone bra gzout;
    setp.lt.u32 %have, %j, %inputLength;
    mov.{ty} %sample, {self.zero};
    @%have mov.u32 %idx, %j;
    @%have ld.global path skip;
    bra gzsample;
gzsample:
    @%have mul.wide.u32 %off, %j, {self.size};
    @%have add.u64 %addr, %input, %off;
    @%have ld.global.{ty} %sample, [%addr];
    mul.{ty} %s, %s1, %f;
    add.{ty} %s, %s, %sample;
    sub.{ty} %s, %s, %s2;
    mov.{ty} %s2, %s1;
    mov.{ty} %s1, %s;
    add.u32 %j, %j, 1;
    bra gzj;
gzout:
{self.cos_of("%cosine", "%ang")}
{self.sin_of("%sine", "%ang")}
    mul.{ty} %rv, %cosine, %s1;
    sub.{ty} %rv, %rv, %s2;
    mul.{ty} %iv, %sine, %s1;
    mov.u32 %idx, %i;
{self.store("%real", "%idx", "%rv")}
{self.store("%imag", "%idx", "%iv")}
    add.u32 %i, %i, %stride;
    bra gzloop;
gzdoue:
    ret;
}}
""".replace("    @%have ld.global path skip;\n", "")

    def dct1(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("dct1")}(
    .param .u64 input, .param .u64 output, .param .u32 n, .param .u32 rows, .param .u32 normalize)
{{
    .reg .pred %jdone, %odd, %norm, %mid, %end0, %end1, %inner;
    .reg .b32 %length, %rows, %normalize, %total, %row, %k, %j, %idx, %base, %last, %nm1;
    .reg .b64 %input, %output;
    .reg .{ty} %sum, %a, %b, %v, %ang, %cosine, %jf, %kf, %den, %sqrt2, %norm0, %scale, %tmp;
{self.index_regs()}
{self.math_regs()}
    ld.param.u64 %input, [input];
    ld.param.u64 %output, [output];
    ld.param.u32 %length, [n];
    ld.param.u32 %rows, [rows];
    ld.param.u32 %normalize, [normalize];
    mul.lo.u32 %total, %rows, %length;
    mov.u32 %nm1, %length;
    sub.u32 %nm1, %nm1, 1;
{self.start_index()}
dctloop:
    setp.ge.u32 %p, %i, %total;
    @%p bra dctdone;
    div.u32 %row, %i, %length;
    rem.u32 %k, %i, %length;
    mul.lo.u32 %base, %row, %length;
    mov.u32 %idx, %base;
{self.load("%a", "%input", "%idx")}
    add.u32 %idx, %base, %nm1;
{self.load("%b", "%input", "%idx")}
    and.b32 %j, %k, 1;
    setp.ne.u32 %odd, %j, 0;
    add.{ty} %sum, %a, %b;
    sub.{ty} %tmp, %a, %b;
    selp.{ty} %sum, %tmp, %sum, %odd;
    setp.ne.u32 %norm, %normalize, 0;
    sqrt.rn.{ty} %sqrt2, {self.two};
    @%norm mul.{ty} %sum, %sum, %sqrt2;
    mov.u32 %j, 1;
dctj:
    setp.ge.u32 %jdone, %j, %nm1;
    @%jdone bra dctscale;
    add.u32 %idx, %base, %j;
{self.load("%v", "%input", "%idx")}
    cvt.rn.{ty}.u32 %jf, %j;
    cvt.rn.{ty}.u32 %kf, %k;
    cvt.rn.{ty}.u32 %den, %nm1;
    mul.{ty} %ang, {self.pi}, %jf;
    mul.{ty} %ang, %ang, %kf;
    div.rn.{ty} %ang, %ang, %den;
{self.cos_of("%cosine", "%ang")}
    mul.{ty} %v, %v, %cosine;
    add.{ty} %v, %v, %v;
    add.{ty} %sum, %sum, %v;
    add.u32 %j, %j, 1;
    bra dctj;
dctscale:
    @!%norm bra dctstore;
    cvt.rn.{ty}.u32 %den, %nm1;
    div.rn.{ty} %norm0, {self.one}, %den;
    sqrt.rn.{ty} %norm0, %norm0;
    mul.{ty} %norm0, %norm0, {self.half};
    mul.{ty} %scale, %norm0, %sqrt2;
    setp.gt.u32 %mid, %k, 0;
    setp.lt.u32 %inner, %k, %nm1;
    and.pred %mid, %mid, %inner;
    @%mid mul.{ty} %sum, %sum, %scale;
    setp.eq.u32 %end0, %k, 0;
    setp.eq.u32 %end1, %k, %nm1;
    or.pred %end0, %end0, %end1;
    @%end0 mul.{ty} %sum, %sum, %norm0;
dctstore:
    mov.u32 %idx, %i;
{self.store("%output", "%idx", "%sum")}
    add.u32 %i, %i, %stride;
    bra dctloop;
dctdone:
    ret;
}}
"""

    def preemphasis(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("preemphasis")}(
    .param .u64 signal, .param .u64 frames, .param .u32 frameSize, .param .u32 hop,
    .param .u32 frameOffset, .param .u32 signalLength, .param .u32 localFrames, .param .{ty} coeff)
{{
    .reg .pred %first, %origin;
    .reg .b32 %frameSize, %hop, %frameOffset, %signalLength, %localFrames, %total, %frame, %s, %start, %src, %global;
    .reg .b64 %signal, %frames;
    .reg .{ty} %coeff, %v, %prev;
    .reg .b32 %bits;
    .reg .b64 %widebits;
{self.index_regs()}
    ld.param.u64 %signal, [signal];
    ld.param.u64 %frames, [frames];
    ld.param.u32 %frameSize, [frameSize];
    ld.param.u32 %hop, [hop];
    ld.param.u32 %frameOffset, [frameOffset];
    ld.param.u32 %signalLength, [signalLength];
    ld.param.u32 %localFrames, [localFrames];
    ld.param.{ty} %coeff, [coeff];
    mul.lo.u32 %total, %localFrames, %frameSize;
    mov.u32 %n, %total;
{self.start_index()}
peloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra pedone;
    div.u32 %frame, %i, %frameSize;
    rem.u32 %s, %i, %frameSize;
    add.u32 %global, %frameOffset, %frame;
    mul.lo.u32 %start, %global, %hop;
    add.u32 %src, %start, %s;
    mov.u32 %localFrames, %src;
{self.load("%v", "%signal", "%src")}
    setp.eq.u32 %first, %s, 0;
    @%first bra pefirst;
    sub.u32 %src, %src, 1;
{self.load("%prev", "%signal", "%src")}
    bra pestore;
pefirst:
    setp.eq.u32 %origin, %start, 0;
    mov.{ty} %prev, {self.zero};
    @%origin bra pestore;
    sub.u32 %src, %start, 1;
{self.load("%prev", "%signal", "%src")}
pestore:
    mul.rn.{ty} %prev, %prev, %coeff;
    {self.keep("%prev")}
    sub.{ty} %v, %v, %prev;
{self.store("%frames", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra peloop;
pedone:
    ret;
}}
"""

    def ar_trig(self) -> str:
        if self.ty == "f32":
            return """
    cvt.f64.f32 %arang, %ang;
    call (%arsin), dsin, (%arang);
    add.f64 %arcos, %arang, 0d3FF921FB54442D18;
    call (%arcos), dsin, (%arcos);
    cvt.rn.f32.f64 %sine, %arsin;
    cvt.rn.f32.f64 %cosine, %arcos;
"""
        return f"""
{self.cos_of("%cosine", "%ang")}
{self.sin_of("%sine", "%ang")}
"""

    def lpc_pack(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lpc_pack")}(
    .param .u64 frames, .param .u64 block, .param .u64 reversed,
    .param .u32 frameSize, .param .u32 fftSize, .param .u32 localFrames)
{{
    .reg .pred %inside, %head, %tail, %tailHi;
    .reg .b32 %frameSize, %fftSize, %localFrames, %total, %frame, %s, %src, %kernel, %half, %edge, %base;
    .reg .b64 %frames, %block, %reversed;
    .reg .{ty} %v;
{self.index_regs()}
    ld.param.u64 %frames, [frames];
    ld.param.u64 %block, [block];
    ld.param.u64 %reversed, [reversed];
    ld.param.u32 %frameSize, [frameSize];
    ld.param.u32 %fftSize, [fftSize];
    ld.param.u32 %localFrames, [localFrames];
    mul.lo.u32 %total, %localFrames, %fftSize;
    mov.u32 %n, %total;
{self.start_index()}
lppack:
    setp.ge.u32 %p, %i, %n;
    @%p bra lppackdone;
    div.u32 %frame, %i, %fftSize;
    rem.u32 %s, %i, %fftSize;
    mov.{ty} %v, {self.zero};
    setp.lt.u32 %inside, %s, %frameSize;
    @!%inside bra lppackstore;
    mul.lo.u32 %base, %frame, %frameSize;
    add.u32 %src, %base, %s;
{self.load("%v", "%frames", "%src")}
lppackstore:
{self.store("%block", "%i", "%v")}
    mov.{ty} %v, {self.zero};
    @!%inside bra lprevstore;
    sub.u32 %kernel, %frameSize, 1;
    shr.u32 %half, %kernel, 1;
    setp.lt.u32 %head, %s, %half;
    sub.u32 %edge, %kernel, %half;
    setp.gt.u32 %tail, %s, %edge;
    setp.le.u32 %tailHi, %s, %kernel;
    and.pred %tail, %tail, %tailHi;
    or.pred %head, %head, %tail;
    mov.u32 %src, %s;
    @%head sub.u32 %src, %kernel, %s;
    mul.lo.u32 %base, %frame, %frameSize;
    add.u32 %src, %base, %src;
{self.load("%v", "%frames", "%src")}
lprevstore:
{self.store("%reversed", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra lppack;
lppackdone:
    ret;
}}
"""

    def lpc_product(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lpc_product")}(
    .param .u64 realA, .param .u64 imagA, .param .u64 realB, .param .u64 imagB,
    .param .u32 count, .param .u32 fftSize)
{{
    .reg .b32 %count, %fftSize;
    .reg .b64 %realA, %imagA, %realB, %imagB;
    .reg .{ty} %ar, %ai, %br, %bi, %nr, %ni, %nf, %prod;
{self.index_regs()}
    ld.param.u64 %realA, [realA];
    ld.param.u64 %imagA, [imagA];
    ld.param.u64 %realB, [realB];
    ld.param.u64 %imagB, [imagB];
    ld.param.u32 %count, [count];
    ld.param.u32 %fftSize, [fftSize];
    mov.u32 %n, %count;
{self.start_index()}
lpprod:
    setp.ge.u32 %p, %i, %n;
    @%p bra lpproddone;
{self.load("%ar", "%realA", "%i")}
{self.load("%ai", "%imagA", "%i")}
{self.load("%br", "%realB", "%i")}
{self.load("%bi", "%imagB", "%i")}
    mul.{ty} %nr, %ar, %br;
    mul.{ty} %prod, %ai, %bi;
    sub.{ty} %nr, %nr, %prod;
    cvt.rn.{ty}.u32 %nf, %fftSize;
    div.rn.{ty} %nr, %nr, %nf;
    mul.{ty} %ni, %nr, %bi;
    mul.{ty} %prod, %ai, %br;
    add.{ty} %ni, %ni, %prod;
    div.rn.{ty} %ni, %ni, %nf;
{self.store("%realA", "%i", "%nr")}
{self.store("%imagA", "%i", "%ni")}
    add.u32 %i, %i, %stride;
    bra lpprod;
lpproddone:
    ret;
}}
"""

    def lpc_lags(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lpc_lags")}(
    .param .u64 inverse, .param .u64 corr,
    .param .u32 fftSize, .param .u32 frameSize, .param .u32 order, .param .u32 localFrames)
{{
    .reg .pred %inside;
    .reg .b32 %fftSize, %frameSize, %order, %localFrames, %lags, %total, %frame, %lag, %index, %src;
    .reg .b64 %inverse, %corr;
    .reg .{ty} %v, %nf;
{self.index_regs()}
    ld.param.u64 %inverse, [inverse];
    ld.param.u64 %corr, [corr];
    ld.param.u32 %fftSize, [fftSize];
    ld.param.u32 %frameSize, [frameSize];
    ld.param.u32 %order, [order];
    ld.param.u32 %localFrames, [localFrames];
    add.u32 %lags, %order, 1;
    mul.lo.u32 %total, %localFrames, %lags;
    mov.u32 %n, %total;
{self.start_index()}
lplag:
    setp.ge.u32 %p, %i, %n;
    @%p bra lplagdone;
    div.u32 %frame, %i, %lags;
    rem.u32 %lag, %i, %lags;
    sub.u32 %index, %frameSize, 1;
    add.u32 %index, %index, %lag;
    mov.{ty} %v, {self.zero};
    setp.lt.u32 %inside, %index, %fftSize;
    @!%inside bra lplagstore;
    mul.lo.u32 %src, %frame, %fftSize;
    add.u32 %src, %src, %index;
{self.load("%v", "%inverse", "%src")}
    cvt.rn.{ty}.u32 %nf, %fftSize;
    mul.{ty} %v, %v, %nf;
lplagstore:
{self.store("%corr", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra lplag;
lplagdone:
    ret;
}}
"""

    def lpc_corr(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lpc_corr")}(
    .param .u64 frames, .param .u64 corr, .param .u32 frameSize, .param .u32 order, .param .u32 localFrames)
{{
    .reg .pred %jdone;
    .reg .b32 %frameSize, %order, %localFrames, %total, %frame, %lag, %j, %count, %idx, %idx2, %base, %lags;
    .reg .b64 %frames, %corr;
    .reg .{ty} %sum, %a, %b;
{self.index_regs()}
    ld.param.u64 %frames, [frames];
    ld.param.u64 %corr, [corr];
    ld.param.u32 %frameSize, [frameSize];
    ld.param.u32 %order, [order];
    ld.param.u32 %localFrames, [localFrames];
    add.u32 %lags, %order, 1;
    mul.lo.u32 %total, %localFrames, %lags;
    mov.u32 %n, %total;
{self.start_index()}
lcloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra lcdone;
    div.u32 %frame, %i, %lags;
    rem.u32 %lag, %i, %lags;
    mul.lo.u32 %base, %frame, %frameSize;
    sub.u32 %count, %frameSize, %lag;
    mov.{ty} %sum, {self.zero};
    mov.u32 %j, 0;
lcj:
    setp.ge.u32 %jdone, %j, %count;
    @%jdone bra lcstore;
    add.u32 %idx, %base, %j;
{self.load("%a", "%frames", "%idx")}
    add.u32 %idx2, %idx, %lag;
{self.load("%b", "%frames", "%idx2")}
    fma.rn.{ty} %sum, %a, %b, %sum;
    add.u32 %j, %j, 1;
    bra lcj;
lcstore:
{self.store("%corr", "%i", "%sum")}
    add.u32 %i, %i, %stride;
    bra lcloop;
lcdone:
    ret;
}}
"""

    def lpc_levinson(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lpc_levinson")}(
    .param .u64 corr, .param .u64 coeff, .param .u64 error, .param .u64 scratch,
    .param .u32 order, .param .u32 frames)
{{
    .reg .pred %idone, %jdone, %ndone, %fdone;
    .reg .b32 %order, %frames, %frame, %step, %j, %nn, %idx, %base, %sbase, %lags, %half, %opp;
    .reg .b64 %corr, %coeff, %error, %scratch;
    .reg .{ty} %err, %lambda, %av, %cv, %tmp, %an, %ain, %prod;
    .reg .b32 %bits;
    .reg .b64 %widebits;
{self.index_regs()}
    ld.param.u64 %corr, [corr];
    ld.param.u64 %coeff, [coeff];
    ld.param.u64 %error, [error];
    ld.param.u64 %scratch, [scratch];
    ld.param.u32 %order, [order];
    ld.param.u32 %frames, [frames];
    add.u32 %lags, %order, 1;
{self.start_index()}
llloop:
    setp.ge.u32 %p, %i, %frames;
    @%p bra lldone;
    mov.u32 %frame, %i;
    mul.lo.u32 %base, %frame, %lags;
    mul.lo.u32 %sbase, %frame, %lags;
    mov.u32 %idx, %base;
{self.load("%err", "%corr", "%idx")}
    mov.u32 %idx, %sbase;
    mov.{ty} %tmp, {self.one};
{self.store("%scratch", "%idx", "%tmp")}
    mov.u32 %j, 1;
llzero:
    setp.gt.u32 %jdone, %j, %order;
    @%jdone bra lli0;
    add.u32 %idx, %sbase, %j;
    mov.{ty} %tmp, {self.zero};
{self.store("%scratch", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra llzero;
lli0:
    mov.u32 %step, 1;
lli:
    setp.gt.u32 %idone, %step, %order;
    @%idone bra llwrite;
    mov.{ty} %lambda, {self.zero};
    mov.u32 %j, 0;
llj:
    setp.ge.u32 %jdone, %j, %step;
    @%jdone bra lldiv;
    add.u32 %idx, %sbase, %j;
{self.load("%av", "%scratch", "%idx")}
    sub.u32 %idx, %step, %j;
    add.u32 %idx, %base, %idx;
{self.load("%cv", "%corr", "%idx")}
    mul.rn.{ty} %prod, %av, %cv;
    {self.keep("%prod")}
    sub.{ty} %lambda, %lambda, %prod;
    add.u32 %j, %j, 1;
    bra llj;
lldiv:
    div.rn.{ty} %lambda, %lambda, %err;
    shr.u32 %half, %step, 1;
    mov.u32 %nn, 0;
lln:
    setp.gt.u32 %ndone, %nn, %half;
    @%ndone bra llerr;
    sub.u32 %opp, %step, %nn;
    add.u32 %idx, %sbase, %nn;
{self.load("%an", "%scratch", "%idx")}
    add.u32 %idx, %sbase, %opp;
{self.load("%ain", "%scratch", "%idx")}
    mul.rn.{ty} %tmp, %lambda, %an;
    {self.keep("%tmp")}
    add.{ty} %tmp, %ain, %tmp;
    mul.rn.{ty} %cv, %lambda, %ain;
    {self.keep("%cv")}
    add.{ty} %cv, %an, %cv;
    add.u32 %idx, %sbase, %nn;
{self.store("%scratch", "%idx", "%cv")}
    add.u32 %idx, %sbase, %opp;
{self.store("%scratch", "%idx", "%tmp")}
    add.u32 %nn, %nn, 1;
    bra lln;
llerr:
    mul.rn.{ty} %prod, %lambda, %lambda;
    {self.keep("%prod")}
    sub.{ty} %prod, {self.one}, %prod;
    mul.rn.{ty} %err, %err, %prod;
    add.u32 %step, %step, 1;
    bra lli;
llwrite:
    mov.u32 %idx, %frame;
{self.store("%error", "%idx", "%err")}
    mov.u32 %j, 0;
llcopy:
    setp.ge.u32 %jdone, %j, %lags;
    @%jdone bra llnext;
    add.u32 %idx, %sbase, %j;
{self.load("%tmp", "%scratch", "%idx")}
    add.u32 %idx, %base, %j;
{self.store("%coeff", "%idx", "%tmp")}
    add.u32 %j, %j, 1;
    bra llcopy;
llnext:
    add.u32 %i, %frame, %stride;
    bra llloop;
lldone:
    ret;
}}
"""

    def lifter(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lifter")}(
    .param .u64 features, .param .u32 featureCount, .param .u32 lifterSize, .param .u32 total)
{{
    .reg .b32 %featureCount, %lifterSize, %total, %slot;
    .reg .b64 %features;
    .reg .{ty} %v, %ang, %sine, %w, %lifterf, %slotf;
{self.index_regs()}
{self.math_regs()}
    ld.param.u64 %features, [features];
    ld.param.u32 %featureCount, [featureCount];
    ld.param.u32 %lifterSize, [lifterSize];
    ld.param.u32 %total, [total];
    mov.u32 %n, %total;
{self.start_index()}
lfloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra lfdone;
    rem.u32 %slot, %i, %featureCount;
    cvt.rn.{ty}.u32 %slotf, %slot;
    cvt.rn.{ty}.u32 %lifterf, %lifterSize;
    mul.{ty} %ang, {self.pi}, %slotf;
    div.rn.{ty} %ang, %ang, %lifterf;
{self.sin_of("%sine", "%ang")}
    mul.{ty} %w, %lifterf, %sine;
    mul.{ty} %w, %w, {self.half};
    add.{ty} %w, %w, {self.one};
{self.load("%v", "%features", "%i")}
    mul.{ty} %v, %v, %w;
{self.store("%features", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra lfloop;
lfdone:
    ret;
}}
"""

    def lpcc_cepstrum(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("lpcc_cepstrum")}(
    .param .u64 coeff, .param .u64 error, .param .u64 output,
    .param .u32 order, .param .u32 featureCount, .param .u32 frames)
{{
    .reg .pred %mdone, %kdone, %second, %limitp, %gainneg, %gainzero;
    .reg .b32 %order, %featureCount, %frames, %frame, %m, %k, %idx, %base, %obase, %plen, %limit, %mk;
    .reg .b64 %coeff, %error, %output;
    .reg .{ty} %gain, %acc, %cv, %cep, %kf, %mf, %tmp, %mv;
{self.index_regs()}
{self.math_regs()}
    ld.param.u64 %coeff, [coeff];
    ld.param.u64 %error, [error];
    ld.param.u64 %output, [output];
    ld.param.u32 %order, [order];
    ld.param.u32 %featureCount, [featureCount];
    ld.param.u32 %frames, [frames];
    add.u32 %plen, %order, 1;
{self.start_index()}
cploop:
    setp.ge.u32 %p, %i, %frames;
    @%p bra cpdone;
    mov.u32 %frame, %i;
    mul.lo.u32 %base, %frame, %plen;
    mul.lo.u32 %obase, %frame, %featureCount;
    mov.u32 %idx, %frame;
{self.load("%gain", "%error", "%idx")}
    setp.lt.{ty} %gainneg, %gain, {self.zero};
    @%gainneg bra cplognan;
    setp.eq.{ty} %gainzero, %gain, {self.zero};
    @%gainzero bra cplogzero;
{self.log_of("%tmp", "%gain", "cplog")}
    bra cplogdone;
cplognan:
    mov.{ty} %tmp, {"0f7FC00000" if ty == "f32" else "0d7FF8000000000000"};
    bra cplogdone;
cplogzero:
    mov.{ty} %tmp, {"0fFF800000" if ty == "f32" else "0dFFF0000000000000"};
cplogdone:
    mov.u32 %idx, %obase;
{self.store("%output", "%idx", "%tmp")}
    mov.u32 %limit, %featureCount;
    setp.lt.u32 %limitp, %plen, %limit;
    @%limitp mov.u32 %limit, %plen;
    mov.u32 %m, 1;
cpm:
    setp.ge.u32 %mdone, %m, %limit;
    @%mdone bra cpsecond0;
    mov.{ty} %acc, {self.zero};
    mov.u32 %k, 1;
cpk:
    setp.ge.u32 %kdone, %k, %m;
    @%kdone bra cpstore;
    add.u32 %idx, %obase, %k;
{self.load("%cep", "%output", "%idx")}
    sub.u32 %mk, %m, %k;
    add.u32 %idx, %base, %mk;
{self.load("%cv", "%coeff", "%idx")}
    cvt.rn.{ty}.u32 %kf, %k;
    mul.{ty} %tmp, %kf, %cep;
    fma.rn.{ty} %acc, %tmp, %cv, %acc;
    add.u32 %k, %k, 1;
    bra cpk;
cpstore:
    add.u32 %idx, %base, %m;
{self.load("%cv", "%coeff", "%idx")}
    neg.{ty} %cv, %cv;
    cvt.rn.{ty}.u32 %mf, %m;
    div.rn.{ty} %acc, %acc, %mf;
    sub.{ty} %tmp, %cv, %acc;
    add.u32 %idx, %obase, %m;
{self.store("%output", "%idx", "%tmp")}
    add.u32 %m, %m, 1;
    bra cpm;
cpsecond0:
    mov.u32 %m, %plen;
cpsecond:
    setp.ge.u32 %mdone, %m, %featureCount;
    @%mdone bra cpnext;
    mov.{ty} %acc, {self.zero};
    mov.u32 %k, 1;
cpk2:
    setp.ge.u32 %kdone, %k, %plen;
    @%kdone bra cpstore2;
    sub.u32 %mk, %m, %k;
    add.u32 %idx, %obase, %mk;
{self.load("%cep", "%output", "%idx")}
    add.u32 %idx, %base, %k;
{self.load("%cv", "%coeff", "%idx")}
    cvt.rn.{ty}.u32 %mf, %mk;
    mul.{ty} %tmp, %mf, %cep;
    fma.rn.{ty} %acc, %tmp, %cv, %acc;
    add.u32 %k, %k, 1;
    bra cpk2;
cpstore2:
    cvt.rn.{ty}.u32 %mf, %m;
    div.rn.{ty} %acc, %acc, %mf;
    neg.{ty} %tmp, %acc;
    add.u32 %idx, %obase, %m;
{self.store("%output", "%idx", "%tmp")}
    add.u32 %m, %m, 1;
    bra cpsecond;
cpnext:
    add.u32 %i, %frame, %stride;
    bra cploop;
cpdone:
    ret;
}}
"""

    def demean(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("demean")}(
    .param .u64 src, .param .u64 dst, .param .u32 length)
{{
    .reg .pred %jdone;
    .reg .b32 %length, %j, %idx;
    .reg .b64 %src, %dst;
    .reg .b64 %addr, %off;
    .reg .{ty} %mean, %v, %lenf;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %length, [length];
    mov.{ty} %mean, {self.zero};
    mov.u32 %j, 0;
dm1:
    setp.ge.u32 %jdone, %j, %length;
    @%jdone bra dmmean;
    mov.u32 %idx, %j;
{self.load("%v", "%src", "%idx")}
    add.{ty} %mean, %mean, %v;
    add.u32 %j, %j, 1;
    bra dm1;
dmmean:
    cvt.rn.{ty}.u32 %lenf, %length;
    div.rn.{ty} %mean, %mean, %lenf;
    mov.u32 %j, 0;
dm2:
    setp.ge.u32 %jdone, %j, %length;
    @%jdone bra dmdone;
    mov.u32 %idx, %j;
{self.load("%v", "%src", "%idx")}
    sub.{ty} %v, %v, %mean;
{self.store("%dst", "%idx", "%v")}
    add.u32 %j, %j, 1;
    bra dm2;
dmdone:
    ret;
}}
"""

    def frame_variance(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("frame_variance")}(
    .param .u64 signal, .param .u64 variance, .param .u32 windowSize, .param .u32 hop, .param .u32 frameIndex)
{{
    .reg .pred %jdone, %low;
    .reg .b32 %windowSize, %hop, %frameIndex, %j, %idx, %offset;
    .reg .b64 %signal, %variance;
    .reg .b64 %addr, %off;
    .reg .{ty} %mean, %v, %delta, %acc, %lenf;
    ld.param.u64 %signal, [signal];
    ld.param.u64 %variance, [variance];
    ld.param.u32 %windowSize, [windowSize];
    ld.param.u32 %hop, [hop];
    ld.param.u32 %frameIndex, [frameIndex];
    mul.lo.u32 %offset, %frameIndex, %hop;
    mov.{ty} %mean, {self.zero};
    mov.u32 %j, 0;
fv1:
    setp.ge.u32 %jdone, %j, %windowSize;
    @%jdone bra fvmean;
    add.u32 %idx, %offset, %j;
{self.load("%v", "%signal", "%idx")}
    add.{ty} %mean, %mean, %v;
    add.u32 %j, %j, 1;
    bra fv1;
fvmean:
    cvt.rn.{ty}.u32 %lenf, %windowSize;
    div.rn.{ty} %mean, %mean, %lenf;
    mov.{ty} %acc, {self.zero};
    mov.u32 %j, 0;
fv2:
    setp.ge.u32 %jdone, %j, %windowSize;
    @%jdone bra fvstore;
    add.u32 %idx, %offset, %j;
{self.load("%v", "%signal", "%idx")}
    sub.{ty} %delta, %v, %mean;
    fma.rn.{ty} %acc, %delta, %delta, %acc;
    add.u32 %j, %j, 1;
    bra fv2;
fvstore:
    div.rn.{ty} %acc, %acc, %lenf;
    setp.lt.{ty} %low, %acc, {lit(ty, 1e-12)};
    @%low mov.{ty} %acc, {lit(ty, 1e-12)};
    mov.u32 %idx, 0;
{self.store("%variance", "%idx", "%acc")}
    ret;
}}
"""

    def scale_power(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("scale_power")}(
    .param .u64 power, .param .u32 count, .param .u32 fftSize)
{{
    .reg .b64 %power;
    .reg .b32 %count, %fftSize;
    .reg .{ty} %v, %den;
{self.index_regs()}
    ld.param.u64 %power, [power];
    ld.param.u32 %count, [count];
    ld.param.u32 %fftSize, [fftSize];
    mov.u32 %n, %count;
    cvt.rn.{ty}.u32 %den, %fftSize;
{self.start_index()}
sploop:
    setp.ge.u32 %p, %i, %n;
    @%p bra spdone;
{self.load("%v", "%power", "%i")}
    div.rn.{ty} %v, %v, %den;
{self.store("%power", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra sploop;
spdone:
    ret;
}}
"""

    def add_into(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("add_into")}(
    .param .u64 dst, .param .u64 src, .param .u32 count)
{{
    .reg .b64 %dst, %src;
    .reg .b32 %count;
    .reg .{ty} %a, %b;
{self.index_regs()}
    ld.param.u64 %dst, [dst];
    ld.param.u64 %src, [src];
    ld.param.u32 %count, [count];
    mov.u32 %n, %count;
{self.start_index()}
ailoop:
    setp.ge.u32 %p, %i, %n;
    @%p bra aidone;
{self.load("%a", "%dst", "%i")}
{self.load("%b", "%src", "%i")}
    add.{ty} %a, %a, %b;
{self.store("%dst", "%i", "%a")}
    add.u32 %i, %i, %stride;
    bra ailoop;
aidone:
    ret;
}}
"""

    def finish_spectrum(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("finish_spectrum")}(
    .param .u64 spectrum, .param .u32 bins, .param .u32 frames, .param .u32 samplingRate)
{{
    .reg .pred %rate, %dbl, %notlast, %inner;
    .reg .b32 %bins, %frames, %samplingRate, %last;
    .reg .b64 %spectrum;
    .reg .{ty} %v, %ff, %ratev;
{self.index_regs()}
    ld.param.u64 %spectrum, [spectrum];
    ld.param.u32 %bins, [bins];
    ld.param.u32 %frames, [frames];
    ld.param.u32 %samplingRate, [samplingRate];
    mov.u32 %n, %bins;
    cvt.rn.{ty}.u32 %ff, %frames;
{self.start_index()}
fsloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra fsdone;
{self.load("%v", "%spectrum", "%i")}
    div.rn.{ty} %v, %v, %ff;
    setp.gt.u32 %rate, %samplingRate, 0;
    @%rate cvt.rn.{ty}.u32 %ratev, %samplingRate;
    @%rate div.rn.{ty} %v, %v, %ratev;
    setp.gt.u32 %dbl, %i, 0;
    sub.u32 %last, %bins, 1;
    setp.lt.u32 %notlast, %i, %last;
    and.pred %inner, %dbl, %notlast;
    @%inner mul.{ty} %v, %v, {self.two};
{self.store("%spectrum", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra fsloop;
fsdone:
    ret;
}}
"""

    def frame_gather(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("frame_gather")}(
    .param .u64 signal, .param .u64 frames, .param .u32 frameSize, .param .u32 hop,
    .param .u32 frameOffset, .param .u32 signalLength, .param .u32 localFrames)
{{
    .reg .pred %inside;
    .reg .b32 %frameSize, %hop, %frameOffset, %signalLength, %localFrames, %total, %frame, %s, %src, %global;
    .reg .b64 %signal, %frames;
    .reg .{ty} %v;
{self.index_regs()}
    ld.param.u64 %signal, [signal];
    ld.param.u64 %frames, [frames];
    ld.param.u32 %frameSize, [frameSize];
    ld.param.u32 %hop, [hop];
    ld.param.u32 %frameOffset, [frameOffset];
    ld.param.u32 %signalLength, [signalLength];
    ld.param.u32 %localFrames, [localFrames];
    mul.lo.u32 %total, %localFrames, %frameSize;
    mov.u32 %n, %total;
{self.start_index()}
fgloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra fgdone;
    div.u32 %frame, %i, %frameSize;
    rem.u32 %s, %i, %frameSize;
    add.u32 %global, %frameOffset, %frame;
    mul.lo.u32 %src, %global, %hop;
    add.u32 %src, %src, %s;
    setp.lt.u32 %inside, %src, %signalLength;
    mov.{ty} %v, {self.zero};
    @%inside mul.wide.u32 %off, %src, {self.size};
    @%inside add.u64 %addr, %signal, %off;
    @%inside ld.global.{ty} %v, [%addr];
{self.store("%frames", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra fgloop;
fgdone:
    ret;
}}
"""

    def frame_pack(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("frame_pack")}(
    .param .u64 frames, .param .u64 blocks, .param .u32 frameSize, .param .u32 fftSize, .param .u32 localFrames)
{{
    .reg .pred %inside;
    .reg .b32 %frameSize, %fftSize, %localFrames, %total, %frame, %s, %src;
    .reg .b64 %frames, %blocks;
    .reg .{ty} %v;
{self.index_regs()}
    ld.param.u64 %frames, [frames];
    ld.param.u64 %blocks, [blocks];
    ld.param.u32 %frameSize, [frameSize];
    ld.param.u32 %fftSize, [fftSize];
    ld.param.u32 %localFrames, [localFrames];
    mul.lo.u32 %total, %localFrames, %fftSize;
    mov.u32 %n, %total;
{self.start_index()}
fploop:
    setp.ge.u32 %p, %i, %n;
    @%p bra fpdone;
    div.u32 %frame, %i, %fftSize;
    rem.u32 %s, %i, %fftSize;
    setp.lt.u32 %inside, %s, %frameSize;
    mov.{ty} %v, {self.zero};
    @%inside mul.lo.u32 %src, %frame, %frameSize;
    @%inside add.u32 %src, %src, %s;
    @%inside mul.wide.u32 %off, %src, {self.size};
    @%inside add.u64 %addr, %frames, %off;
    @%inside ld.global.{ty} %v, [%addr];
{self.store("%blocks", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra fploop;
fpdone:
    ret;
}}
"""

    def complex_exp(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("complex_exp")}(
    .param .u64 real, .param .u64 imag, .param .u32 n, .param .{ty} delay)
{{
    .reg .b64 %real, %imag;
    .reg .b32 %count, %mid;
    .reg .{ty} %delay, %mag, %phase, %gain, %cosine, %sine, %jf, %midf, %corr, %re, %im;
{self.index_regs()}
{self.math_regs()}
    ld.param.u64 %real, [real];
    ld.param.u64 %imag, [imag];
    ld.param.u32 %count, [n];
    ld.param.{ty} %delay, [delay];
    mov.u32 %n, %count;
    shr.u32 %mid, %n, 1;
    cvt.rn.{ty}.u32 %midf, %mid;
{self.start_index()}
celoop:
    setp.ge.u32 %p, %i, %n;
    @%p bra cedone;
{self.load("%re", "%real", "%i")}
{self.load("%im", "%imag", "%i")}
    cvt.rn.{ty}.u32 %jf, %i;
    mul.{ty} %corr, {self.pi}, %delay;
    mul.{ty} %corr, %corr, %jf;
    div.rn.{ty} %corr, %corr, %midf;
    add.{ty} %phase, %im, %corr;
{self.exp_of("%gain", "%re")}
{self.cos_of("%cosine", "%phase")}
{self.sin_of("%sine", "%phase")}
    mul.{ty} %re, %gain, %cosine;
    mul.{ty} %im, %gain, %sine;
{self.store("%real", "%i", "%re")}
{self.store("%imag", "%i", "%im")}
    add.u32 %i, %i, %stride;
    bra celoop;
cedone:
    ret;
}}
"""

    def square_scale(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("square_scale")}(
    .param .u64 data, .param .u32 count)
{{
    .reg .b64 %data;
    .reg .b32 %count;
    .reg .{ty} %v;
{self.index_regs()}
    ld.param.u64 %data, [data];
    ld.param.u32 %count, [count];
    mov.u32 %n, %count;
{self.start_index()}
sqloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra sqdone;
{self.load("%v", "%data", "%i")}
    mul.{ty} %v, %v, %v;
    mul.{ty} %v, %v, {lit(ty, 4.0)};
{self.store("%data", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra sqloop;
sqdone:
    ret;
}}
"""

    def phase_diff(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("phase_diff")}(
    .param .u64 src, .param .u64 dst, .param .u32 count)
{{
    .reg .b64 %src, %dst;
    .reg .b32 %count, %other;
    .reg .{ty} %a, %b, %v;
{self.index_regs()}
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %count, [count];
    mov.u32 %n, %count;
{self.start_index()}
pdloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra pddone;
{self.load("%a", "%src", "%i")}
    sub.u32 %other, %count, 1;
    sub.u32 %other, %other, %i;
{self.load("%b", "%src", "%other")}
    sub.{ty} %v, %a, %b;
    mul.{ty} %v, %v, %v;
{self.store("%dst", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra pdloop;
pddone:
    ret;
}}
"""

    def spectrum_map(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("spectrum_map")}(
    .param .u64 real, .param .u64 imag, .param .u64 dst, .param .u32 count, .param .u32 fftSize, .param .u32 kind)
{{
    .reg .pred %mag, %norm;
    .reg .b64 %real, %imag, %dst;
    .reg .b32 %count, %fftSize, %kind, %bit;
    .reg .{ty} %re, %im, %v, %den;
{self.index_regs()}
    ld.param.u64 %real, [real];
    ld.param.u64 %imag, [imag];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %count, [count];
    ld.param.u32 %fftSize, [fftSize];
    ld.param.u32 %kind, [kind];
    mov.u32 %n, %count;
    cvt.rn.{ty}.u32 %den, %fftSize;
{self.start_index()}
smloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra smdone;
{self.load("%re", "%real", "%i")}
{self.load("%im", "%imag", "%i")}
    mul.{ty} %v, %re, %re;
    fma.rn.{ty} %v, %im, %im, %v;
    and.b32 %bit, %kind, 1;
    setp.ne.u32 %mag, %bit, 0;
    @%mag sqrt.rn.{ty} %v, %v;
    and.b32 %bit, %kind, 2;
    setp.ne.u32 %norm, %bit, 0;
    @%norm div.rn.{ty} %v, %v, %den;
{self.store("%dst", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra smloop;
smdone:
    ret;
}}
"""

    def nonlinearity(self) -> str:
        ty = self.ty
        nan = "0f7FC00000" if ty == "f32" else "0d7FF8000000000000"
        eps = f32(1.401298464324817e-45) if ty == "f32" else f64(4.9406564584124654e-324)
        return f"""
.visible .entry {self.name("nonlinearity")}(
    .param .u64 data, .param .u32 count, .param .u32 mode, .param .{ty} floor, .param .{ty} epsilon)
{{
    .reg .pred %none, %nat, %lg, %db, %cube, %neg, %zero;
    .reg .b64 %data;
    .reg .b32 %count, %mode;
    .reg .{ty} %floor, %epsilon, %v, %tmp;
{self.index_regs()}
{self.math_regs()}
    ld.param.u64 %data, [data];
    ld.param.u32 %count, [count];
    ld.param.u32 %mode, [mode];
    ld.param.{ty} %floor, [floor];
    ld.param.{ty} %epsilon, [epsilon];
    mov.u32 %n, %count;
{self.start_index()}
nlloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra nldone;
    setp.eq.u32 %none, %mode, 0;
    @%none bra nlnext;
{self.load("%v", "%data", "%i")}
    setp.eq.u32 %nat, %mode, 1;
    setp.eq.u32 %lg, %mode, 2;
    setp.eq.u32 %db, %mode, 3;
    setp.eq.u32 %cube, %mode, 4;
    @%nat bra nllog;
    @%lg bra nllog;
    @%db bra nldb;
    @%cube bra nlcube;
    bra nlnext;
nllog:
    max.{ty} %v, %v, %floor;
{self.log_of("%tmp", "%v", "nllog")}
    @%lg div.rn.{ty} %tmp, %tmp, {lit(ty, 2.302585092994046)};
    mov.{ty} %v, %tmp;
    bra nlstore;
nldb:
    max.{ty} %v, %v, %floor;
    add.{ty} %v, %v, %epsilon;
{self.log_of("%tmp", "%v", "nldb")}
    div.rn.{ty} %tmp, %tmp, {lit(ty, 2.302585092994046)};
    mul.{ty} %v, %tmp, {lit(ty, 10.0)};
    bra nlstore;
nlcube:
    setp.lt.{ty} %neg, %v, {self.zero};
    @%neg bra nlnan;
    setp.eq.{ty} %zero, %v, {self.zero};
    @%zero bra nlstore;
{self.log_of("%tmp", "%v", "nlcube")}
    mul.{ty} %tmp, %tmp, {lit(ty, 0.33)};
{self.exp_of("%v", "%tmp")}
    bra nlstore;
nlnan:
    mov.{ty} %v, {nan};
nlstore:
{self.store("%data", "%i", "%v")}
nlnext:
    add.u32 %i, %i, %stride;
    bra nlloop;
nldone:
    ret;
}}
"""

    def sum_squares(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("sum_squares")}(
    .param .u64 src, .param .u64 dst, .param .u32 length)
{{
    .reg .pred %jdone;
    .reg .b32 %length, %j, %idx;
    .reg .b64 %src, %dst;
    .reg .b64 %addr, %off;
    .reg .{ty} %sum, %v;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %length, [length];
    mov.{ty} %sum, {self.zero};
    mov.u32 %j, 0;
ssloop:
    setp.ge.u32 %jdone, %j, %length;
    @%jdone bra ssstore;
    mov.u32 %idx, %j;
{self.load("%v", "%src", "%idx")}
    fma.rn.{ty} %sum, %v, %v, %sum;
    add.u32 %j, %j, 1;
    bra ssloop;
ssstore:
    mov.u32 %idx, 0;
{self.store("%dst", "%idx", "%sum")}
    ret;
}}
"""

    def add_epsilon(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("add_epsilon")}(
    .param .u64 data, .param .u32 count, .param .{ty} epsilon)
{{
    .reg .b64 %data;
    .reg .b32 %count;
    .reg .{ty} %epsilon, %v;
{self.index_regs()}
    ld.param.u64 %data, [data];
    ld.param.u32 %count, [count];
    ld.param.{ty} %epsilon, [epsilon];
    mov.u32 %n, %count;
{self.start_index()}
aeloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra aedone;
{self.load("%v", "%data", "%i")}
    add.{ty} %v, %v, %epsilon;
{self.store("%data", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra aeloop;
aedone:
    ret;
}}
"""

    def scale_norm(self) -> str:
        ty = self.ty
        return f"""
.visible .entry {self.name("scale_norm")}(
    .param .u64 data, .param .u32 count, .param .{ty} factor)
{{
    .reg .b64 %data;
    .reg .b32 %count;
    .reg .{ty} %factor, %v;
{self.index_regs()}
    ld.param.u64 %data, [data];
    ld.param.u32 %count, [count];
    ld.param.{ty} %factor, [factor];
    mov.u32 %n, %count;
{self.start_index()}
snloop:
    setp.ge.u32 %p, %i, %n;
    @%p bra sndone;
{self.load("%v", "%data", "%i")}
    mul.{ty} %v, %v, %factor;
{self.store("%data", "%i", "%v")}
    add.u32 %i, %i, %stride;
    bra snloop;
sndone:
    ret;
}}
"""
