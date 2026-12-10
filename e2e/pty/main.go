package main

import (
	"fmt"
	"io"
	"os"
	"os/exec"
	"strings"
	"time"

	"charm.land/cvt"
	"github.com/charmbracelet/x/xpty"
)

func firstPrompt(s string) string {
	for _, l := range strings.Split(s, "\n") {
		t := strings.TrimRight(l, "\r ")
		if strings.Contains(t, "❯") && !strings.Contains(t, "Run any command") && !strings.Contains(t, "Try:") {
			return t
		}
	}
	return ""
}

func run(root, moduleDir, startDir, cachePath string, actions func(emu *cvt.SafeEmulator), wait time.Duration, capture bool) string {
	cols, rows := 170, 22
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()
	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-File",
		root+`\spike\run-module.ps1`, "-ModuleDir", moduleDir)
	cmd.Dir = startDir
	cmd.Env = append(os.Environ(), "TERM=xterm-256color", "W10K_CACHE_PATH="+cachePath)
	if err := p.Start(cmd); err != nil {
		panic(err)
	}
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)
	time.Sleep(wait)
	if actions != nil {
		actions(emu)
	}
	var s string
	if capture {
		s = emu.String()
	}
	emu.SendText("exit\r")
	time.Sleep(400 * time.Millisecond)
	return s
}

func main() {
	root := `C:\Users\jesus\proyectos\w10k`
	moduleDir := root + `\out\W10k-test`
	repoA := os.Getenv("TEMP") + `\w10k-repo-a`
	cachePath := os.Getenv("TEMP") + `\w10k-persist-test.json`
	_ = os.Remove(cachePath)

	// Shell 1: warm repoA, let the cache flush, then exit.
	run(root, moduleDir, repoA, cachePath, func(emu *cvt.SafeEmulator) {
		emu.SendText("echo ok\r")
		time.Sleep(1500 * time.Millisecond)
	}, 4500*time.Millisecond, false)

	fi, err := os.Stat(cachePath)
	if err != nil {
		fmt.Println("CACHE FILE MISSING:", err)
	} else {
		fmt.Printf("cache file: %d bytes\n", fi.Size())
	}

	// Shell 2: fresh process; first prompt must already show alpha from disk.
	screen := run(root, moduleDir, repoA, cachePath, nil, 2500*time.Millisecond, true)
	fmt.Println("==== SHELL 2 FIRST PROMPT ====")
	fmt.Println(firstPrompt(screen))
	fmt.Println("has-alpha:", strings.Contains(firstPrompt(screen), "alpha"))
	fmt.Println("==== SHELL 2 SCREEN ====")
	fmt.Println(screen)
}