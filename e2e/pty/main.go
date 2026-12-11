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

func dump(emu *cvt.SafeEmulator, label string) {
	fmt.Printf("\n===== %s =====\n", label)
	for _, l := range strings.Split(emu.String(), "\n") {
		t := strings.TrimRight(l, "\r ")
		if t != "" { fmt.Printf("| %s\n", t) }
	}
}

func send(emu *cvt.SafeEmulator, s string, ms int) {
	emu.SendText(s)
	time.Sleep(time.Duration(ms) * time.Millisecond)
}

func main() {
	root := `C:\Users\jesus\proyectos\w10k`
	cfg := os.Getenv("TEMP") + `\w10k-wiz2-cfg.json`
	_ = os.Remove(cfg)
	cols, rows := 150, 26
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()
	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-File",
		root+`\spike\run-module.ps1`, "-ModuleDir", root+`\out\W10k-o2`)
	cmd.Dir = root
	cmd.Env = append(os.Environ(), "TERM=xterm-256color", "W10K_CONFIG_PATH="+cfg,
		"W10K_CACHE_PATH="+os.Getenv("TEMP")+`\w10k-wiz2-cache.json`)
	if err := p.Start(cmd); err != nil { panic(err) }
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)
	time.Sleep(4000 * time.Millisecond)

	send(emu, "w10k configure\r", 1300)
	dump(emu, "Q1 glyph test")
	send(emu, "\r", 700)      // Q1 recommended
	dump(emu, "Q2 style")
	send(emu, "3", 800)       // Rainbow
	dump(emu, "Q3 height")
	send(emu, "\r", 600)      // one line
	dump(emu, "Q4 transient")
	send(emu, "2", 600)       // transient yes
	dump(emu, "Q5 right prompt")
	send(emu, "2", 800)       // right yes
	dump(emu, "Q6 save")
	send(emu, "\r", 1100)     // save
	dump(emu, "after save")
	send(emu, "Get-Content $env:W10K_CONFIG_PATH -Raw\r", 900)
	dump(emu, "saved json")
	send(emu, "echo hi\r", 1300)
	dump(emu, "real prompt")
	send(emu, "exit\r", 400)
}