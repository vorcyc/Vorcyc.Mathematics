"""PTX templates for the dense linear kernels. expand_kernels.py emits both widths."""

GEMM = r'''
.visible .entry gemm_@@TY@@(
    .param .u64 a, .param .u64 b, .param .u64 c,
    .param .u32 rows, .param .u32 depth, .param .u32 cols)
{
    .reg .pred %p, %inA, %inB, %ok;
    .reg .b32 %tx, %tr, %tc, %tilesN, %br, %bc, %row, %col;
    .reg .b32 %rows, %depth, %cols, %k0, %kk, %aCol, %bRow, %idx, %tmp;
    .reg .b64 %a, %b, %c, %addr, %off, %base;
    .reg .@@TY@@ %acc, %av, %bv, %zero;
    ld.param.u64 %a, [a];
    ld.param.u64 %b, [b];
    ld.param.u64 %c, [c];
    ld.param.u32 %rows, [rows];
    ld.param.u32 %depth, [depth];
    ld.param.u32 %cols, [cols];
    mov.u32 %tx, %tid.x;
    mov.u32 %tmp, %ctaid.x;
    shr.u32 %tr, %tx, 4;
    and.b32 %tc, %tx, 15;
    add.u32 %tilesN, %cols, 15;
    shr.u32 %tilesN, %tilesN, 4;
    div.u32 %br, %tmp, %tilesN;
    rem.u32 %bc, %tmp, %tilesN;
    shl.b32 %row, %br, 4;
    add.u32 %row, %row, %tr;
    shl.b32 %col, %bc, 4;
    add.u32 %col, %col, %tc;
    mov.@@TY@@ %zero, @@ZERO@@;
    mov.@@TY@@ %acc, %zero;
    cvta.shared.u64 %base, dynsmem;
    mov.u32 %k0, 0;
kloop:
    setp.ge.u32 %p, %k0, %depth;
    @%p bra kdone;
    add.u32 %aCol, %k0, %tc;
    setp.lt.u32 %inA, %row, %rows;
    setp.lt.u32 %inB, %aCol, %depth;
    and.pred %ok, %inA, %inB;
    mov.@@TY@@ %av, %zero;
    @!%ok bra astore;
    mad.lo.u32 %idx, %row, %depth, %aCol;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %av, [%addr];
astore:
    mad.lo.u32 %idx, %tr, 16, %tc;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %base, %off;
    st.shared.@@TY@@ [%addr], %av;
    add.u32 %bRow, %k0, %tr;
    setp.lt.u32 %inA, %bRow, %depth;
    setp.lt.u32 %inB, %col, %cols;
    and.pred %ok, %inA, %inB;
    mov.@@TY@@ %bv, %zero;
    @!%ok bra bstore;
    mad.lo.u32 %idx, %bRow, %cols, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %b, %off;
    ld.global.@@TY@@ %bv, [%addr];
bstore:
    mad.lo.u32 %idx, %tr, 16, %tc;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %base, %off;
    mov.u64 %off, @@TILE@@;
    add.u64 %addr, %addr, %off;
    st.shared.@@TY@@ [%addr], %bv;
    bar.sync 0;
    mov.u32 %kk, 0;
dot:
    setp.ge.u32 %p, %kk, 16;
    @%p bra dotdone;
    mad.lo.u32 %idx, %tr, 16, %kk;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %base, %off;
    ld.shared.@@TY@@ %av, [%addr];
    mad.lo.u32 %idx, %kk, 16, %tc;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %base, %off;
    mov.u64 %off, @@TILE@@;
    add.u64 %addr, %addr, %off;
    ld.shared.@@TY@@ %bv, [%addr];
    fma.rn.@@TY@@ %acc, %av, %bv, %acc;
    add.u32 %kk, %kk, 1;
    bra dot;
dotdone:
    bar.sync 0;
    add.u32 %k0, %k0, 16;
    bra kloop;
kdone:
    setp.ge.u32 %p, %row, %rows;
    @%p bra done;
    setp.ge.u32 %p, %col, %cols;
    @%p bra done;
    mad.lo.u32 %idx, %row, %cols, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %c, %off;
    st.global.@@TY@@ [%addr], %acc;
done:
    ret;
}
'''

PACK = r'''
.visible .entry pack_@@TY@@(
    .param .u64 src, .param .u32 ld, .param .u32 row0, .param .u32 col0,
    .param .u32 rows, .param .u32 cols, .param .u64 dst)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %r, %c, %row, %col, %idx;
    .reg .b32 %ld, %row0, %col0, %rows, %cols;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %v;
    ld.param.u64 %src, [src];
    ld.param.u32 %ld, [ld];
    ld.param.u32 %row0, [row0];
    ld.param.u32 %col0, [col0];
    ld.param.u32 %rows, [rows];
    ld.param.u32 %cols, [cols];
    ld.param.u64 %dst, [dst];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
    mul.lo.u32 %n, %rows, %cols;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    div.u32 %r, %i, %cols;
    rem.u32 %c, %i, %cols;
    add.u32 %row, %row0, %r;
    add.u32 %col, %col0, %c;
    mad.lo.u32 %idx, %row, %ld, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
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

SUB_BLOCK = r'''
.visible .entry sub_block_@@TY@@(
    .param .u64 dst, .param .u32 ld, .param .u32 row0, .param .u32 col0,
    .param .u64 src, .param .u32 rows, .param .u32 cols)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %stride, %tx, %bdx, %bx, %gdx, %r, %c, %row, %col, %idx;
    .reg .b32 %ld, %row0, %col0, %rows, %cols;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %v, %s;
    ld.param.u64 %dst, [dst];
    ld.param.u32 %ld, [ld];
    ld.param.u32 %row0, [row0];
    ld.param.u32 %col0, [col0];
    ld.param.u64 %src, [src];
    ld.param.u32 %rows, [rows];
    ld.param.u32 %cols, [cols];
    mov.u32 %tx, %tid.x;
    mov.u32 %bdx, %ntid.x;
    mov.u32 %bx, %ctaid.x;
    mov.u32 %gdx, %nctaid.x;
    mad.lo.u32 %i, %bx, %bdx, %tx;
    mul.lo.u32 %stride, %gdx, %bdx;
    mul.lo.u32 %n, %rows, %cols;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    div.u32 %r, %i, %cols;
    rem.u32 %c, %i, %cols;
    add.u32 %row, %row0, %r;
    add.u32 %col, %col0, %c;
    mad.lo.u32 %idx, %row, %ld, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %dst, %off;
    ld.global.@@TY@@ %v, [%addr];
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %s, [%addr];
    sub.@@TY@@ %v, %v, %s;
    mad.lo.u32 %idx, %row, %ld, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %dst, %off;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, %stride;
    bra loop;
done:
    ret;
}
'''

DIAG_ADD = r'''
.visible .entry diag_add_@@TY@@(
    .param .u64 a, .param .u32 n, .param .u32 start, .param .@@TY@@ lambda)
{
    .reg .pred %p;
    .reg .b32 %i, %n, %start, %idx;
    .reg .b64 %a, %addr, %off;
    .reg .@@TY@@ %v, %lambda;
    ld.param.u64 %a, [a];
    ld.param.u32 %n, [n];
    ld.param.u32 %start, [start];
    ld.param.@@TY@@ %lambda, [lambda];
    mov.u32 %i, %start;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra done;
    mad.lo.u32 %idx, %i, %n, %i;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %v, [%addr];
    add.@@TY@@ %v, %v, %lambda;
    st.global.@@TY@@ [%addr], %v;
    add.u32 %i, %i, 1;
    bra loop;
done:
    ret;
}
'''

MAX_ABS = r'''
.visible .entry max_abs_@@TY@@(
    .param .u64 src, .param .u64 dst, .param .u32 n)
{
    .reg .pred %p;
    .reg .b32 %i, %n;
    .reg .b64 %src, %dst, %addr, %off;
    .reg .@@TY@@ %v, %acc, %zero;
    ld.param.u64 %src, [src];
    ld.param.u64 %dst, [dst];
    ld.param.u32 %n, [n];
    mov.@@TY@@ %zero, @@ZERO@@;
    mov.@@TY@@ %acc, %zero;
    mov.u32 %i, 0;
loop:
    setp.ge.u32 %p, %i, %n;
    @%p bra store;
    mul.wide.u32 %off, %i, @@SZ@@;
    add.u64 %addr, %src, %off;
    ld.global.@@TY@@ %v, [%addr];
    abs.@@TY@@ %v, %v;
    max.@@TY@@ %acc, %acc, %v;
    add.u32 %i, %i, 1;
    bra loop;
store:
    mov.u64 %addr, %dst;
    st.global.@@TY@@ [%addr], %acc;
    ret;
}
'''

# MAX_ABS uses @@ZERO@@ but the caller of MAX_ABS in linear_algebra only replaces TY and SZ.
# Fix: linear_algebra also replaces ZERO for MAX_ABS. I will update the caller.

CHOL_PANEL = r'''
.visible .entry chol_panel_@@TY@@(
    .param .u64 a, .param .u32 n, .param .u32 k, .param .u32 kb, .param .u64 flag)
{
    .reg .pred %p, %pos;
    .reg .b32 %n, %k, %kb, %j, %pcol, %i, %end, %idx, %one;
    .reg .b64 %a, %flag, %addr, %off;
    .reg .@@TY@@ %sum, %diag, %left, %right, %val, %zero;
    ld.param.u64 %a, [a];
    ld.param.u32 %n, [n];
    ld.param.u32 %k, [k];
    ld.param.u32 %kb, [kb];
    ld.param.u64 %flag, [flag];
    mov.@@TY@@ %zero, @@ZERO@@;
    mov.u32 %one, 1;
    mov.u32 %j, 0;
jloop:
    setp.ge.u32 %p, %j, %kb;
    @%p bra done;
    mov.@@TY@@ %sum, %zero;
    mov.u32 %pcol, 0;
psum:
    setp.ge.u32 %p, %pcol, %j;
    @%p bra psumdone;
    add.u32 %idx, %k, %j;
    mad.lo.u32 %idx, %idx, %n, %k;
    add.u32 %idx, %idx, %pcol;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %left, [%addr];
    fma.rn.@@TY@@ %sum, %left, %left, %sum;
    add.u32 %pcol, %pcol, 1;
    bra psum;
psumdone:
    add.u32 %idx, %k, %j;
    mad.lo.u32 %idx, %idx, %n, %k;
    add.u32 %idx, %idx, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %diag, [%addr];
    sub.@@TY@@ %diag, %diag, %sum;
    setp.gt.@@TY@@ %pos, %diag, %zero;
    @%pos bra positive;
    mov.u32 %idx, 1;
    st.global.u32 [%flag], %idx;
    bra done;
positive:
    sqrt.rn.@@TY@@ %diag, %diag;
    st.global.@@TY@@ [%addr], %diag;
    add.u32 %i, %j, 1;
    sub.u32 %end, %n, %k;
irow:
    setp.ge.u32 %p, %i, %end;
    @%p bra jnext;
    mov.@@TY@@ %sum, %zero;
    mov.u32 %pcol, 0;
isum:
    setp.ge.u32 %p, %pcol, %j;
    @%p bra isumdone;
    add.u32 %idx, %k, %i;
    mad.lo.u32 %idx, %idx, %n, %k;
    add.u32 %idx, %idx, %pcol;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %left, [%addr];
    add.u32 %idx, %k, %j;
    mad.lo.u32 %idx, %idx, %n, %k;
    add.u32 %idx, %idx, %pcol;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %right, [%addr];
    fma.rn.@@TY@@ %sum, %left, %right, %sum;
    add.u32 %pcol, %pcol, 1;
    bra isum;
isumdone:
    add.u32 %idx, %k, %i;
    mad.lo.u32 %idx, %idx, %n, %k;
    add.u32 %idx, %idx, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %val, [%addr];
    sub.@@TY@@ %val, %val, %sum;
    div.rn.@@TY@@ %val, %val, %diag;
    st.global.@@TY@@ [%addr], %val;
    add.u32 %i, %i, 1;
    bra irow;
jnext:
    add.u32 %j, %j, 1;
    bra jloop;
done:
    ret;
}
'''

CHOL_SOLVE = r'''
.visible .entry chol_solve_@@TY@@(
    .param .u64 lower, .param .u64 b, .param .u64 x,
    .param .u32 n, .param .u32 rhs)
{
    .reg .pred %p;
    .reg .b32 %n, %rhs, %col, %i, %j, %idx;
    .reg .b64 %l, %b, %x, %addr, %off;
    .reg .@@TY@@ %sum, %val, %diag, %zero;
    ld.param.u64 %l, [lower];
    ld.param.u64 %b, [b];
    ld.param.u64 %x, [x];
    ld.param.u32 %n, [n];
    ld.param.u32 %rhs, [rhs];
    mov.@@TY@@ %zero, @@ZERO@@;
    mov.u32 %col, 0;
cols:
    setp.ge.u32 %p, %col, %rhs;
    @%p bra done;
    mov.u32 %i, 0;
fwd:
    setp.ge.u32 %p, %i, %n;
    @%p bra back;
    mad.lo.u32 %idx, %i, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %b, %off;
    ld.global.@@TY@@ %sum, [%addr];
    mov.u32 %j, 0;
fwdj:
    setp.ge.u32 %p, %j, %i;
    @%p bra fwddiv;
    mad.lo.u32 %idx, %i, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %l, %off;
    ld.global.@@TY@@ %val, [%addr];
    mad.lo.u32 %idx, %j, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    ld.global.@@TY@@ %diag, [%addr];
    neg.@@TY@@ %val, %val;
    fma.rn.@@TY@@ %sum, %val, %diag, %sum;
    add.u32 %j, %j, 1;
    bra fwdj;
fwddiv:
    mad.lo.u32 %idx, %i, %n, %i;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %l, %off;
    ld.global.@@TY@@ %diag, [%addr];
    div.rn.@@TY@@ %sum, %sum, %diag;
    mad.lo.u32 %idx, %i, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    st.global.@@TY@@ [%addr], %sum;
    add.u32 %i, %i, 1;
    bra fwd;
back:
    mov.u32 %i, %n;
backrow:
    setp.eq.u32 %p, %i, 0;
    @%p bra nextcol;
    sub.u32 %i, %i, 1;
    mad.lo.u32 %idx, %i, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    ld.global.@@TY@@ %sum, [%addr];
    add.u32 %j, %i, 1;
backj:
    setp.ge.u32 %p, %j, %n;
    @%p bra backdiv;
    mad.lo.u32 %idx, %j, %n, %i;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %l, %off;
    ld.global.@@TY@@ %val, [%addr];
    mad.lo.u32 %idx, %j, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    ld.global.@@TY@@ %diag, [%addr];
    neg.@@TY@@ %val, %val;
    fma.rn.@@TY@@ %sum, %val, %diag, %sum;
    add.u32 %j, %j, 1;
    bra backj;
backdiv:
    mad.lo.u32 %idx, %i, %n, %i;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %l, %off;
    ld.global.@@TY@@ %diag, [%addr];
    div.rn.@@TY@@ %sum, %sum, %diag;
    mad.lo.u32 %idx, %i, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    st.global.@@TY@@ [%addr], %sum;
    bra backrow;
nextcol:
    add.u32 %col, %col, 1;
    bra cols;
done:
    ret;
}
'''

LU_PANEL = r'''
.visible .entry lu_panel_@@TY@@(
    .param .u64 a, .param .u32 n, .param .u32 k, .param .u32 kb,
    .param .u64 pivot, .param .u64 flag, .param .@@TY@@ cutoff)
{
    .reg .pred %p, %better, %small;
    .reg .b32 %n, %k, %kb, %col, %end, %i, %best, %j, %idx, %piv, %other, %one;
    .reg .b64 %a, %pivot, %flag, %addr, %off, %addr2;
    .reg .@@TY@@ %bestV, %val, %otherV, %diag, %factor, %cutoff, %zero;
    ld.param.u64 %a, [a];
    ld.param.u32 %n, [n];
    ld.param.u32 %k, [k];
    ld.param.u32 %kb, [kb];
    ld.param.u64 %pivot, [pivot];
    ld.param.u64 %flag, [flag];
    ld.param.@@TY@@ %cutoff, [cutoff];
    mov.@@TY@@ %zero, @@ZERO@@;
    mov.u32 %one, 1;
    mov.u32 %col, %k;
    add.u32 %end, %k, %kb;
cols:
    setp.ge.u32 %p, %col, %end;
    @%p bra trsm;
    mov.u32 %best, %col;
    mad.lo.u32 %idx, %col, %n, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %bestV, [%addr];
    abs.@@TY@@ %bestV, %bestV;
    add.u32 %i, %col, 1;
scan:
    setp.ge.u32 %p, %i, %n;
    @%p bra scanned;
    mad.lo.u32 %idx, %i, %n, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %val, [%addr];
    abs.@@TY@@ %val, %val;
    setp.gt.@@TY@@ %better, %val, %bestV;
    @!%better bra scannext;
    mov.@@TY@@ %bestV, %val;
    mov.u32 %best, %i;
scannext:
    add.u32 %i, %i, 1;
    bra scan;
scanned:
    setp.le.@@TY@@ %small, %bestV, %cutoff;
    @!%small bra pivotok;
    st.global.u32 [%flag], %one;
    bra done;
pivotok:
    setp.eq.u32 %p, %best, %col;
    @%p bra factors;
    mov.u32 %j, 0;
swaprow:
    setp.ge.u32 %p, %j, %n;
    @%p bra swappivot;
    mad.lo.u32 %idx, %col, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %val, [%addr];
    mad.lo.u32 %idx, %best, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr2, %a, %off;
    ld.global.@@TY@@ %otherV, [%addr2];
    st.global.@@TY@@ [%addr], %otherV;
    st.global.@@TY@@ [%addr2], %val;
    add.u32 %j, %j, 1;
    bra swaprow;
swappivot:
    mul.wide.u32 %off, %col, 4;
    add.u64 %addr, %pivot, %off;
    ld.global.u32 %piv, [%addr];
    mul.wide.u32 %off, %best, 4;
    add.u64 %addr2, %pivot, %off;
    ld.global.u32 %other, [%addr2];
    st.global.u32 [%addr], %other;
    st.global.u32 [%addr2], %piv;
factors:
    mad.lo.u32 %idx, %col, %n, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %diag, [%addr];
    add.u32 %i, %col, 1;
elim:
    setp.ge.u32 %p, %i, %n;
    @%p bra nextcol;
    mad.lo.u32 %idx, %i, %n, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %factor, [%addr];
    div.rn.@@TY@@ %factor, %factor, %diag;
    st.global.@@TY@@ [%addr], %factor;
    add.u32 %j, %col, 1;
elimj:
    setp.ge.u32 %p, %j, %end;
    @%p bra elimnext;
    mad.lo.u32 %idx, %col, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %val, [%addr];
    mul.@@TY@@ %val, %factor, %val;
    mad.lo.u32 %idx, %i, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %otherV, [%addr];
    sub.@@TY@@ %otherV, %otherV, %val;
    st.global.@@TY@@ [%addr], %otherV;
    add.u32 %j, %j, 1;
    bra elimj;
elimnext:
    add.u32 %i, %i, 1;
    bra elim;
nextcol:
    add.u32 %col, %col, 1;
    bra cols;
trsm:
    mov.u32 %j, %end;
trsmj:
    setp.ge.u32 %p, %j, %n;
    @%p bra done;
    mov.u32 %i, %k;
trsmi:
    setp.ge.u32 %p, %i, %end;
    @%p bra trsmnext;
    mad.lo.u32 %idx, %i, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %val, [%addr];
    mov.u32 %col, %k;
trsmp:
    setp.ge.u32 %p, %col, %i;
    @%p bra trsmstore;
    mad.lo.u32 %idx, %i, %n, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %factor, [%addr];
    neg.@@TY@@ %factor, %factor;
    mad.lo.u32 %idx, %col, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %otherV, [%addr];
    fma.rn.@@TY@@ %val, %factor, %otherV, %val;
    add.u32 %col, %col, 1;
    bra trsmp;
trsmstore:
    mad.lo.u32 %idx, %i, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    st.global.@@TY@@ [%addr], %val;
    add.u32 %i, %i, 1;
    bra trsmi;
trsmnext:
    add.u32 %j, %j, 1;
    bra trsmj;
done:
    ret;
}
'''

LU_SOLVE = r'''
.visible .entry lu_solve_@@TY@@(
    .param .u64 factors, .param .u64 pivot, .param .u64 b, .param .u64 x,
    .param .u32 n, .param .u32 rhs)
{
    .reg .pred %p;
    .reg .b32 %n, %rhs, %col, %i, %j, %idx, %src;
    .reg .b64 %a, %pivot, %b, %x, %addr, %off;
    .reg .@@TY@@ %sum, %val, %other, %diag, %zero;
    ld.param.u64 %a, [factors];
    ld.param.u64 %pivot, [pivot];
    ld.param.u64 %b, [b];
    ld.param.u64 %x, [x];
    ld.param.u32 %n, [n];
    ld.param.u32 %rhs, [rhs];
    mov.@@TY@@ %zero, @@ZERO@@;
    mov.u32 %col, 0;
cols:
    setp.ge.u32 %p, %col, %rhs;
    @%p bra done;
    mov.u32 %i, 0;
fwd:
    setp.ge.u32 %p, %i, %n;
    @%p bra back;
    mul.wide.u32 %off, %i, 4;
    add.u64 %addr, %pivot, %off;
    ld.global.u32 %src, [%addr];
    mad.lo.u32 %idx, %src, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %b, %off;
    ld.global.@@TY@@ %sum, [%addr];
    mov.u32 %j, 0;
fwdj:
    setp.ge.u32 %p, %j, %i;
    @%p bra fwdstore;
    mad.lo.u32 %idx, %i, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %val, [%addr];
    mad.lo.u32 %idx, %j, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    ld.global.@@TY@@ %other, [%addr];
    neg.@@TY@@ %val, %val;
    fma.rn.@@TY@@ %sum, %val, %other, %sum;
    add.u32 %j, %j, 1;
    bra fwdj;
fwdstore:
    mad.lo.u32 %idx, %i, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    st.global.@@TY@@ [%addr], %sum;
    add.u32 %i, %i, 1;
    bra fwd;
back:
    mov.u32 %i, %n;
backrow:
    setp.eq.u32 %p, %i, 0;
    @%p bra nextcol;
    sub.u32 %i, %i, 1;
    mad.lo.u32 %idx, %i, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    ld.global.@@TY@@ %sum, [%addr];
    add.u32 %j, %i, 1;
backj:
    setp.ge.u32 %p, %j, %n;
    @%p bra backdiv;
    mad.lo.u32 %idx, %i, %n, %j;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %val, [%addr];
    mad.lo.u32 %idx, %j, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    ld.global.@@TY@@ %other, [%addr];
    neg.@@TY@@ %val, %val;
    fma.rn.@@TY@@ %sum, %val, %other, %sum;
    add.u32 %j, %j, 1;
    bra backj;
backdiv:
    mad.lo.u32 %idx, %i, %n, %i;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %a, %off;
    ld.global.@@TY@@ %diag, [%addr];
    div.rn.@@TY@@ %sum, %sum, %diag;
    mad.lo.u32 %idx, %i, %rhs, %col;
    mul.wide.u32 %off, %idx, @@SZ@@;
    add.u64 %addr, %x, %off;
    st.global.@@TY@@ [%addr], %sum;
    bra backrow;
nextcol:
    add.u32 %col, %col, 1;
    bra cols;
done:
    ret;
}
'''
