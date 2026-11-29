//go:build !windows

package main

import (
	"fmt"
	"os"
	"os/exec"
)

func prepareCommand(command *exec.Cmd) {}
func showError(message string)         { fmt.Fprintln(os.Stderr, message) }
