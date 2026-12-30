; Windows x64, AVX, positive multiples of 16 bytes only.
; The destination for VectorWrite can be write combined. Never read it.
OPTION CASEMAP:NONE
.code
PUBLIC VectorWrite
VectorWrite PROC
    ; rcx = target, rdx = source, r8d = length
body32:
    cmp r8d,32
    jb tail16
    vmovdqu ymm0,ymmword ptr [rdx]
    vmovdqu ymmword ptr [rcx],ymm0
    add rcx,32
    add rdx,32
    sub r8d,32
    jmp body32
tail16:
    test r8d,r8d
    jz complete
    vmovdqu xmm0,xmmword ptr [rdx]
    vmovdqu xmmword ptr [rcx],xmm0
complete:
    sfence
    vzeroupper
    ret
VectorWrite ENDP
PUBLIC ClearOrdinary
ClearOrdinary PROC
    ; rcx = ordinary RAM, edx = length
    vpxor xmm0,xmm0,xmm0
next16:
    vmovdqu xmmword ptr [rcx],xmm0
    add rcx,16
    sub edx,16
    jnz next16
    vzeroupper
    ret
ClearOrdinary ENDP
; Supplemental routines use AVX1 and valid multiples of 16. Never access a D3D write pointer for reading.
PUBLIC BulkCopy
BulkCopy PROC
    cmp r8d,128
    jb bc32
bc128:
    vmovdqu ymm0,ymmword ptr [rdx]
    vmovdqu ymm1,ymmword ptr [rdx+32]
    vmovdqu ymm2,ymmword ptr [rdx+64]
    vmovdqu ymm3,ymmword ptr [rdx+96]
    vmovdqu ymmword ptr [rcx],ymm0
    vmovdqu ymmword ptr [rcx+32],ymm1
    vmovdqu ymmword ptr [rcx+64],ymm2
    vmovdqu ymmword ptr [rcx+96],ymm3
    add rcx,128
    add rdx,128
    sub r8d,128
    cmp r8d,128
    jae bc128
bc32:
    cmp r8d,32
    jb bc16
    vmovdqu ymm0,ymmword ptr [rdx]
    vmovdqu ymmword ptr [rcx],ymm0
    add rcx,32
    add rdx,32
    sub r8d,32
    jmp bc32
bc16:
    test r8d,r8d
    jz bcDone
    vmovdqu xmm0,xmmword ptr [rdx]
    vmovdqu xmmword ptr [rcx],xmm0
bcDone:
    vzeroupper
    ret
BulkCopy ENDP
PUBLIC FastClear
FastClear PROC
    vpxor xmm0,xmm0,xmm0
    cmp edx,128
    jb cl32
cl128:
    vmovdqu ymmword ptr [rcx],ymm0
    vmovdqu ymmword ptr [rcx+32],ymm0
    vmovdqu ymmword ptr [rcx+64],ymm0
    vmovdqu ymmword ptr [rcx+96],ymm0
    add rcx,128
    sub edx,128
    cmp edx,128
    jae cl128
cl32:
    cmp edx,32
    jb cl16
    vmovdqu ymmword ptr [rcx],ymm0
    add rcx,32
    sub edx,32
    jmp cl32
cl16:
    test edx,edx
    jz clDone
    vmovdqu xmmword ptr [rcx],xmm0
clDone:
    vzeroupper
    ret
FastClear ENDP
PUBLIC WriteFence
WriteFence PROC
    sfence
    ret
WriteFence ENDP
; Return 1 iff every byte is equal. Inputs are ordinary CPU memory; no GPU reads.
PUBLIC EqualBlocks
EqualBlocks PROC
    cmp r8d,128
    jb cm32
cm128:
    vmovdqu ymm0,ymmword ptr [rcx]
    vmovdqu ymm1,ymmword ptr [rcx+32]
    vmovdqu ymm2,ymmword ptr [rcx+64]
    vmovdqu ymm3,ymmword ptr [rcx+96]
    vxorps ymm0,ymm0,ymmword ptr [rdx]
    vxorps ymm1,ymm1,ymmword ptr [rdx+32]
    vxorps ymm2,ymm2,ymmword ptr [rdx+64]
    vxorps ymm3,ymm3,ymmword ptr [rdx+96]
    vorps ymm0,ymm0,ymm1
    vorps ymm2,ymm2,ymm3
    vorps ymm0,ymm0,ymm2
    vptest ymm0,ymm0
    jnz cmBad
    add rcx,128
    add rdx,128
    sub r8d,128
    cmp r8d,128
    jae cm128
cm32:
    cmp r8d,32
    jb cm16
    vmovdqu ymm0,ymmword ptr [rcx]
    vxorps ymm0,ymm0,ymmword ptr [rdx]
    vptest ymm0,ymm0
    jnz cmBad
    add rcx,32
    add rdx,32
    sub r8d,32
    jmp cm32
cm16:
    test r8d,r8d
    jz cmGood
    vmovdqu xmm0,xmmword ptr [rcx]
    vxorps xmm0,xmm0,xmmword ptr [rdx]
    vptest xmm0,xmm0
    jnz cmBad
cmGood:
    mov eax,1
    vzeroupper
    ret
cmBad:
    xor eax,eax
    vzeroupper
    ret
EqualBlocks ENDP
PUBLIC StreamCopy
StreamCopy PROC
    test rcx,31
    jnz BulkCopy
    cmp r8d,128
    jb sc32
sc128:
    vmovdqu ymm0,ymmword ptr [rdx]
    vmovdqu ymm1,ymmword ptr [rdx+32]
    vmovdqu ymm2,ymmword ptr [rdx+64]
    vmovdqu ymm3,ymmword ptr [rdx+96]
    vmovntdq ymmword ptr [rcx],ymm0
    vmovntdq ymmword ptr [rcx+32],ymm1
    vmovntdq ymmword ptr [rcx+64],ymm2
    vmovntdq ymmword ptr [rcx+96],ymm3
    add rcx,128
    add rdx,128
    sub r8d,128
    cmp r8d,128
    jae sc128
sc32:
    cmp r8d,32
    jb sc16
    vmovdqu ymm0,ymmword ptr [rdx]
    vmovntdq ymmword ptr [rcx],ymm0
    add rcx,32
    add rdx,32
    sub r8d,32
    jmp sc32
sc16:
    test r8d,r8d
    jz scDone
    vmovdqu xmm0,xmmword ptr [rdx]
    vmovntdq xmmword ptr [rcx],xmm0
scDone:
    vzeroupper
    ret
StreamCopy ENDP

; DeltaWrite(mapped WC [write only], fresh RAM, previous RAM, positive bytes multiple of 16).
; Any region written to WC is also written to the mirror; writes are fenced by caller.
; The calling code must first observe the page's GPU event, not just a retired CPU frame.
PUBLIC DeltaWrite
DeltaWrite PROC
    xor eax,eax
dwLoop:
    cmp r9d,128
    jb dwCheck16
    vmovdqu ymm0,ymmword ptr [rdx]
    vmovdqu ymm1,ymmword ptr [rdx+32]
    vmovdqu ymm2,ymmword ptr [rdx+64]
    vmovdqu ymm3,ymmword ptr [rdx+96]
    vxorps ymm0,ymm0,ymmword ptr [r8]
    vxorps ymm1,ymm1,ymmword ptr [r8+32]
    vxorps ymm2,ymm2,ymmword ptr [r8+64]
    vxorps ymm3,ymm3,ymmword ptr [r8+96]
    vorps ymm0,ymm0,ymm1
    vorps ymm2,ymm2,ymm3
    vorps ymm0,ymm0,ymm2
    vptest ymm0,ymm0
    jnz dwDifferent
    add rcx,128
    add rdx,128
    add r8,128
    sub r9d,128
    jnz dwLoop
    jmp dwExit
dwDifferent:
    mov r10d,128
    jmp dwWalk
dwCheck16:
    mov r10d,r9d
dwWalk:
    vmovdqu xmm0,xmmword ptr [rdx]
    vxorps xmm1,xmm0,xmmword ptr [r8]
    vptest xmm1,xmm1
    jz dwNext
    vmovdqu xmmword ptr [rcx],xmm0
    vmovdqu xmmword ptr [r8],xmm0
    add eax,16
dwNext:
    add rcx,16
    add rdx,16
    add r8,16
    sub r9d,16
    sub r10d,16
    jnz dwWalk
    test r9d,r9d
    jnz dwLoop
dwExit:
    vzeroupper
    ret
DeltaWrite ENDP
END
