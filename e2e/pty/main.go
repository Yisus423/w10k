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

func dump(emu *cvt.SafeEmulator, label string, cols int) {
	fmt.Printf("\n===== %s =====\n", label)
	bad := 0
	for _, l := range strings.Split(emu.String(), "\n") {
		t := strings.TrimRight(l, "\r ")
		if t == "" { continue }
		vis := len([]rune(strings.ReplaceAll(t, "\t", "    ")))
		flag := ""
		if vis > cols { flag = "  <== OVERFLOW"; bad++ }
		if strings.Contains(t, "?") && !strings.Contains(t, "What") { /* inspect below */ }
		fmt.Printf("| %s%s\n", t, flag)
	}
	_ = bad
}

func main() {
	root := `C:\Users\jesus\proyectos\w10k`
	cfg := os.Getenv("TEMP") + `\w10k-final-cfg.json`
	_ = os.Remove(cfg)
	cols, rows := 150, 24
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()
	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-File",
		root+`\spike\run-module.ps1`, "-ModuleDir", root+`\out\W10k-test`)
	cmd.Dir = root
	cmd.Env = append(os.Environ(), "TERM=xterm-256color", "W10K_CONFIG_PATH="+cfg,
		"W10K_CACHE_PATH="+os.Getenv("TEMP")+`\w10k-final-cache.json`)
	if err := p.Start(cmd); err != nil { panic(err) }
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)
	time.Sleep(4000 * time.Millisecond)

	emu.SendText("w10k configure\r")
	time.Sleep(1200 * time.Millisecond)
	emu.SendText("5"); time.Sleep(250 * time.Millisecond)
	emu.SendText("\r"); time.Sleep(600 * time.Millisecond)
	dump(emu, "Lean + right ON (fixed)", cols)

	emu.SendText("1"); time.Sleep(200 * time.Millisecond)
	emu.SendText("\x1b[C"); time.Sleep(250 * time.Millisecond)
	emu.SendText("\x1b[C"); time.Sleep(600 * time.Millisecond)
	dump(emu, "Rainbow + right ON", cols)

	emu.SendText("3"); time.Sleep(200 * time.Millisecond)
	emu.SendText("\r"); time.Sleep(600 * time.Millisecond)
	dump(emu, "Rainbow + two-line", cols)

	emu.SendText("\x1b"); time.Sleep(700 * time.Millisecond)
	emu.SendText("echo ok\r"); time.Sleep(1100 * time.Millisecond)
	dump(emu, "real prompt (must not be PS>)", cols)

	emu.SendText("exit\r"); time.Sleep(300 * time.Millisecond)
}