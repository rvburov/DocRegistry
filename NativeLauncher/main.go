// Загрузчик задает локальные пути до старта .NET, включая распаковку single-file.
package main

import (
	"bytes"
	"crypto/sha256"
	_ "embed"
	"encoding/hex"
	"errors"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
)

//go:embed payload.txt
var application []byte

//go:embed go-license.txt
var goLicense string

func main() {
	if len(os.Args) == 2 && os.Args[1] == "--third-party-notices" {
		fmt.Print(goLicense)
		return
	}
	code, err := run(os.Args[1:])
	if err != nil {
		showError("Не удалось запустить регистрацию КД.\n\n" + err.Error() +
			"\n\nНужны права записи в папку программы. Данные в другие папки не переносятся.")
	}
	os.Exit(code)
}

func run(args []string) (int, error) {
	executable, err := os.Executable()
	if err != nil {
		return 1, err
	}
	data := filepath.Join(filepath.Dir(executable), ".localdata")
	environment, err := localEnvironment(os.Environ(), data)
	if err != nil {
		return 1, err
	}
	digest := sha256.Sum256(application)
	destination := filepath.Join(data, "application", hex.EncodeToString(digest[:]), "DocRegistry.Application.exe")
	if err = ensureApplication(destination, application, digest); err != nil {
		return 1, err
	}
	command := exec.Command(destination, args...)
	command.Env = environment
	command.Stdin, command.Stdout, command.Stderr = os.Stdin, os.Stdout, os.Stderr
	prepareCommand(command)
	if err = command.Run(); err != nil {
		var exit *exec.ExitError
		if errors.As(err, &exit) {
			return exit.ExitCode(), fmt.Errorf("Программа завершилась с кодом %d", exit.ExitCode())
		}
		return 1, err
	}
	return 0, nil
}

func localEnvironment(inherited []string, data string) ([]string, error) {
	paths := map[string]string{
		"DOCREGISTRY_DATA_DIRECTORY":     data,
		"DOTNET_BUNDLE_EXTRACT_BASE_DIR": filepath.Join(data, "bundle"),
		"DOTNET_CLI_HOME":                filepath.Join(data, "dotnet-home"),
		"TEMP":                           filepath.Join(data, "tmp"), "TMP": filepath.Join(data, "tmp"), "TMPDIR": filepath.Join(data, "tmp"),
		"XDG_CACHE_HOME": filepath.Join(data, "cache"), "XDG_CONFIG_HOME": filepath.Join(data, "config"),
		"XDG_DATA_HOME": filepath.Join(data, "share"), "XDG_STATE_HOME": filepath.Join(data, "state"),
		"XDG_RUNTIME_DIR": filepath.Join(data, "runtime"),
		"APPDATA":         filepath.Join(data, "config"),
		"LOCALAPPDATA":    filepath.Join(data, "cache"),
	}
	for _, path := range paths {
		if err := os.MkdirAll(path, 0700); err != nil {
			return nil, err
		}
	}
	result := make([]string, 0, len(inherited)+len(paths))
	for _, entry := range inherited {
		name, _, _ := strings.Cut(entry, "=")
		if _, replace := paths[strings.ToUpper(name)]; !replace {
			result = append(result, entry)
		}
	}
	for name, path := range paths {
		result = append(result, name+"="+path)
	}
	return result, nil
}

func ensureApplication(destination string, content []byte, digest [32]byte) error {
	if validApplication(destination, int64(len(content)), digest) {
		return nil
	}
	if err := os.MkdirAll(filepath.Dir(destination), 0700); err != nil {
		return err
	}
	file, err := os.CreateTemp(filepath.Dir(destination), ".payload-*")
	if err != nil {
		return err
	}
	defer os.Remove(file.Name())
	if _, err = io.Copy(file, bytes.NewReader(content)); err == nil {
		err = file.Chmod(0700)
	}
	if err == nil {
		err = file.Sync()
	}
	closeError := file.Close()
	if err != nil {
		return err
	}
	if closeError != nil {
		return closeError
	}
	if err = os.Rename(file.Name(), destination); err != nil {
		// Другой экземпляр мог уже подготовить и запустить тот же файл.
		if validApplication(destination, int64(len(content)), digest) {
			return nil
		}
		return err
	}
	return nil
}

func validApplication(path string, size int64, digest [32]byte) bool {
	file, err := os.Open(path)
	if err != nil {
		return false
	}
	defer file.Close()
	info, err := file.Stat()
	if err != nil || !info.Mode().IsRegular() || info.Size() != size {
		return false
	}
	hash := sha256.New()
	if _, err = io.Copy(hash, file); err != nil {
		return false
	}
	return bytes.Equal(hash.Sum(nil), digest[:])
}
