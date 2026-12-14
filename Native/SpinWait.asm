; Optional x64 benchmark for the last part of the wait. The deadline stays
; in QPC ticks, including on machines where QPC is independent of the TSC.
EXTERN __imp_QueryPerformanceCounter:QWORD
.code
SpinUntilQpc PROC FRAME
    sub rsp, 38h
    .allocstack 38h
    .endprolog
    mov [rsp+28h], rcx
read_clock:
    lea rcx, [rsp+20h]
    call QWORD PTR [__imp_QueryPerformanceCounter]
    test eax, eax
    jz finished
    mov rax, [rsp+20h]
    cmp rax, [rsp+28h]
    jge finished
    pause
    jmp read_clock
finished:
    add rsp, 38h
    ret
SpinUntilQpc ENDP
END
