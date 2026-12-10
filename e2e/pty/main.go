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

func promptLines(s string) []string {
	var out []string
	for _, l := range strings.Split(s, "\n") {
		t := strings.TrimRight(l, "\r ")
		if strings.Contains(t, "❯") && !strings.Contains(t, "Run any command") {
			out = append(out, t)
		}
	}
	return out
}

func main() {
	root := `C:\Users\jesus\proyectos\w10k`
	moduleDir := root + `\out\W10k-test`
	t := os.Getenv("TEMP")
	repoA := t + `\w10k-repo-a`
	deep := repoA + `\deep\nested`
	repoB := t + `\w10k-repo-b`
	cols, rows := 170, 24
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()

	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-File",
		root+`\spike\run-module.ps1`, "-ModuleDir", moduleDir)
	cmd.Dir = repoA
	cmd.Env = append(os.Environ(), "TERM=xterm-256color")
	if err := p.Start(cmd); err != nil {
		panic(err)
	}
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)

	time.Sleep(4500 * time.Millisecond)
	emu.SendText("echo ok\r")
	time.Sleep(900 * time.Millisecond)

	// intra-repo cd: must reuse the warm repo status instantly (alpha, no delay)
	emu.SendText("cd " + deep + "\r")
	time.Sleep(700 * time.Millisecond)

	// cross-repo cd: beta; never alpha
	emu.SendText("cd " + repoB + "\r")
	time.Sleep(1400 * time.Millisecond)
	emu.SendText("echo ok\r")
	time.Sleep(900 * time.Millisecond)

	screen := emu.String()
	fmt.Println("==== FULL SCREEN ====")
	fmt.Println(screen)
	fmt.Println("==== PROMPT LINES ====")
	for i, l := range promptLines(screen) {
		fmt.Printf("[%d] %s\n", i, l)
	}
	fmt.Println("count-alpha:", strings.Count(screen, "alpha"))
	fmt.Println("count-beta :", strings.Count(screen, "beta"))

	emu.SendText("exit\r")
	time.Sleep(300 * time.Millisecond)
}