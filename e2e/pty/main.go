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
		if t != "" {
			fmt.Printf("| %s\n", t)
		}
	}
}

func send(emu *cvt.SafeEmulator, s string, ms int) {
	emu.SendText(s)
	time.Sleep(time.Duration(ms) * time.Millisecond)
}

func main() {
	if os.Getenv("W10K_PTY_MODE") == "real" {
		runReal()
		return
	}
	root := `C:\Users\jesus\proyectos\w10k`
	cfg := os.Getenv("TEMP") + `\w10k-wiz3-cfg.json`
	_ = os.Remove(cfg)
	cols, rows := 150, 40
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()
	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-File",
		root+`\spike\run-module.ps1`, "-ModuleDir", root+`\out\W10k-o3`)
	cmd.Dir = root
	cmd.Env = append(os.Environ(), "TERM=xterm-256color", "W10K_CONFIG_PATH="+cfg,
		"W10K_CACHE_PATH="+os.Getenv("TEMP")+`\w10k-wiz3-cache.json`)
	if err := p.Start(cmd); err != nil { panic(err) }
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)
	time.Sleep(4500 * time.Millisecond)

	send(emu, "w10k doctor\r", 9000)
	dump(emu, "doctor")

	send(emu, "w10k configure\r", 2500)
	dump(emu, "Q1 font")

	send(emu, "y", 800)
	dump(emu, "Q2 style (preview per option)")

	send(emu, "3", 900)
	dump(emu, "Q3 prompt colors (TrueColor/256/8)")

	send(emu, "3", 900)
	dump(emu, "Q4 height (one line)")

	send(emu, "1", 800)
	dump(emu, "Q5 transient")

	send(emu, "y", 800)
	dump(emu, "Q6 right prompt")

	send(emu, "y", 900)
	dump(emu, "Q7 time (24-hour)")

	send(emu, "2", 900)
	dump(emu, "Q8 finish")

	send(emu, "y", 1200)
	dump(emu, "saved")

	send(emu, "Get-Content $env:W10K_CONFIG_PATH -Raw\r", 900)
	dump(emu, "saved json")

	send(emu, "echo hi\r", 1400)
	dump(emu, "real prompt")
	send(emu, "exit\r", 400)
}
// runReal launches a shell exactly like the Windows Terminal profile: -NoProfile plus a
// dot-sourced startup file. It verifies the prompt the user actually sees, not a dev import.
func runReal() {
	cols, rows := 150, 40
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()
	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-Command", `. $HOME\.config\powershell\profile.ps1`)
	cmd.Dir = `C:\Users\jesus\proyectos\w10k`
	cmd.Env = append(os.Environ(), "TERM=xterm-256color")
	if err := p.Start(cmd); err != nil {
		panic(err)
	}
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)
	time.Sleep(7000 * time.Millisecond)
	dump(emu, "startup prompt")
	send(emu, "echo hi\r", 2500)
	dump(emu, "after echo")
	send(emu, "exit\r", 800)
}
