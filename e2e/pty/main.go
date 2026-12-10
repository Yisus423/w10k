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

func main() {
	root := `C:\Users\jesus\proyectos\w10k`
	cfg := os.Getenv("TEMP") + `\w10k-transient-cfg.json`
	_ = os.WriteFile(cfg, []byte(`{"Version":1,"Preset":"Lean","Separator":"Nerd","TransientPrompt":true}`), 0644)

	cols, rows := 150, 18
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()
	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-File",
		root+`\spike\run-module.ps1`, "-ModuleDir", root+`\out\W10k-test`)
	cmd.Dir = root
	cmd.Env = append(os.Environ(), "TERM=xterm-256color", "W10K_CONFIG_PATH="+cfg, "W10K_CACHE_PATH="+os.Getenv("TEMP")+`\w10k-t6-cache.json`)
	if err := p.Start(cmd); err != nil { panic(err) }
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)
	time.Sleep(4500 * time.Millisecond)
	emu.SendText("echo hello\r")
	time.Sleep(1200 * time.Millisecond)
	emu.SendText("echo world\r")
	time.Sleep(1200 * time.Millisecond)
	screen := emu.String()

	fmt.Println("=== SCREEN ===")
	for _, l := range strings.Split(screen, "\n") {
		t := strings.TrimRight(l, "\r ")
		if t != "" { fmt.Printf("| %s\n", t) }
	}
	// The collapsed line keeps the command but drops the path/branch/exit sign cluster.
	collapsed := 0
	for _, l := range strings.Split(screen, "\n") {
		t := strings.TrimRight(l, "\r ")
		if strings.Contains(t, "echo ") && !strings.Contains(t, "proyectos/w10k") && !strings.Contains(t, "feat/w10k-v1") {
			collapsed++
		}
	}
	full := 0
	for _, l := range strings.Split(screen, "\n") {
		if strings.Contains(l, "proyectos/w10k") && strings.Contains(l, "feat/w10k-v1") { full++ }
	}
	fmt.Println("collapsed-command-lines:", collapsed)
	fmt.Println("full-prompt-lines:", full)
	emu.SendText("exit\r")
	time.Sleep(300 * time.Millisecond)
}