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
	cols, rows := 150, 20
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()
	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-File",
		root+`\spike\run-module.ps1`, "-ModuleDir", root+`\out\W10k-test`)
	cmd.Dir = root
	cmd.Env = append(os.Environ(), "TERM=xterm-256color", "W10K_CACHE_PATH="+os.Getenv("TEMP")+`\w10k-regress.json`)
	if err := p.Start(cmd); err != nil { panic(err) }
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)
	time.Sleep(4500 * time.Millisecond)
	emu.SendText("echo ok\r")
	time.Sleep(1000 * time.Millisecond)
	screen := emu.String()
	last := ""
	for _, l := range strings.Split(screen, "\n") {
		t := strings.TrimRight(l, "\r ")
		if strings.Contains(t, "❯") && !strings.Contains(t, "Run any") { last = t }
	}
	fmt.Println("last prompt:", last)
	fmt.Println("has-branch:", strings.Contains(last, "feat/w10k-v1"))
	fmt.Println("has-counts:", strings.Contains(last, "!"), strings.Contains(last, "?"))
	emu.SendText("exit\r")
	time.Sleep(300 * time.Millisecond)
}