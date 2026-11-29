package main

import (
	"fmt"
	"os"
	"os/exec"
	"syscall"
	"unsafe"
)

func prepareCommand(command *exec.Cmd) {
	command.SysProcAttr = &syscall.SysProcAttr{CreationFlags: 0x08000000}
	// При двойном щелчке у GUI-процесса может не быть стандартных дескрипторов.
	if _, err := syscall.GetFileType(syscall.Handle(os.Stdin.Fd())); err != nil {
		command.Stdin = nil
	}
	if _, err := syscall.GetFileType(syscall.Handle(os.Stdout.Fd())); err != nil {
		command.Stdout = nil
	}
	if _, err := syscall.GetFileType(syscall.Handle(os.Stderr.Fd())); err != nil {
		command.Stderr = nil
	}
}

func showError(message string) {
	fmt.Fprintln(os.Stderr, message)
	if os.Getenv("DOCREGISTRY_NO_ERROR_DIALOG") == "1" {
		return
	}
	text, _ := syscall.UTF16PtrFromString(message)
	title, _ := syscall.UTF16PtrFromString("Регистрация КД")
	syscall.NewLazyDLL("user32.dll").NewProc("MessageBoxW").Call(0,
		uintptr(unsafe.Pointer(text)), uintptr(unsafe.Pointer(title)), 0x10)
}
