package main

import (
	"bytes"
	"crypto/sha256"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"testing"
)

func TestLocalEnvironmentReplacesInheritedPaths(t *testing.T) {
	data := filepath.Join(t.TempDir(), "Программа с пробелами", ".localdata")
	environment, err := localEnvironment([]string{"PATH=unchanged", "TEMP=outside", "temp=outside-too",
		"DOTNET_BUNDLE_EXTRACT_BASE_DIR=outside", "DOCREGISTRY_DATA_DIRECTORY=outside"}, data)
	if err != nil {
		t.Fatal(err)
	}
	seen := make(map[string]bool)
	for _, entry := range environment {
		name, value, _ := strings.Cut(entry, "=")
		if name == "PATH" {
			if value != "unchanged" {
				t.Fatal(entry)
			}
			continue
		}
		if seen[strings.ToUpper(name)] {
			t.Fatal("duplicate environment", name)
		}
		seen[strings.ToUpper(name)] = true
		relative, err := filepath.Rel(data, value)
		if err != nil || relative == ".." || strings.HasPrefix(relative, ".."+string(filepath.Separator)) {
			t.Fatal(entry)
		}
		if info, err := os.Stat(value); err != nil || !info.IsDir() {
			t.Fatal("missing local directory", entry)
		}
	}
	for _, required := range []string{"TEMP", "TMP", "TMPDIR", "DOTNET_BUNDLE_EXTRACT_BASE_DIR", "DOCREGISTRY_DATA_DIRECTORY"} {
		if !seen[required] {
			t.Fatal("missing environment", required)
		}
	}
}

func TestCachedApplicationIsVerifiedReusedAndRepaired(t *testing.T) {
	destination := filepath.Join(t.TempDir(), "cache", "application.exe")
	content := []byte("test application")
	digest := sha256.Sum256(content)
	if err := ensureApplication(destination, content, digest); err != nil {
		t.Fatal(err)
	}
	before, _ := os.Stat(destination)
	if err := ensureApplication(destination, content, digest); err != nil {
		t.Fatal(err)
	}
	after, _ := os.Stat(destination)
	if !before.ModTime().Equal(after.ModTime()) {
		t.Fatal("cached file rewritten")
	}
	if err := os.WriteFile(destination, []byte("broken application"), 0700); err != nil {
		t.Fatal(err)
	}
	if err := ensureApplication(destination, content, digest); err != nil {
		t.Fatal(err)
	}
	actual, _ := os.ReadFile(destination)
	if !bytes.Equal(actual, content) {
		t.Fatal("cache not repaired")
	}
	files, _ := filepath.Glob(filepath.Join(filepath.Dir(destination), ".payload-*"))
	if len(files) != 0 {
		t.Fatal("temporary files remain", files)
	}
}

func TestConcurrentFirstStartsKeepTheApplicationIntact(t *testing.T) {
	destination := filepath.Join(t.TempDir(), "cache", "application.exe")
	content := bytes.Repeat([]byte("application"), 10000)
	digest := sha256.Sum256(content)
	var workers sync.WaitGroup
	for i := 0; i < 8; i++ {
		workers.Add(1)
		go func() {
			defer workers.Done()
			if err := ensureApplication(destination, content, digest); err != nil {
				t.Error(err)
			}
		}()
	}
	workers.Wait()
	if !validApplication(destination, int64(len(content)), digest) {
		t.Fatal("application is corrupted")
	}
}
