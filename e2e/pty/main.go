package main

import (
	"fmt"
	"io"
	"os"
	"os/exec"
	"time"

	"charm.land/cvt"
	"github.com/charmbracelet/x/xpty"
)

func main() {
	root := `C:\Users\jesus\proyectos\w10k`
	moduleDir := root + `\out\W10k-test`
	cols, rows := 160, 24
	p, _ := xpty.NewPty(cols, rows)
	defer p.Close()

	cmd := exec.Command("pwsh", "-NoLogo", "-NoExit", "-NoProfile", "-File",
		root+`\spike\run-module.ps1`, "-ModuleDir", moduleDir)
	cmd.Dir = root
	cmd.Env = append(os.Environ(), "TERM=xterm-256color")
	if err := p.Start(cmd); err != nil {
		panic(err)
	}
	emu := cvt.NewSafeEmulator(cols, rows)
	defer emu.Close()
	go io.Copy(p, emu)
	go io.Copy(emu, p)

	time.Sleep(4500 * time.Millisecond)
	emu.SendText("cd $env:TEMP\r")
	time.Sleep(1200 * time.Millisecond)
	fmt.Println("==== cd $env:TEMP (non-repo) ====")
	fmt.Println(emu.String())
	pos := emu.CursorPosition()
	fmt.Printf("cursor %d,%d\n", pos.X, pos.Y)

	emu.SendText("cd C:\\Users\\jesus\\proyectos\\w10k\r")
	time.Sleep(1200 * time.Millisecond)
	fmt.Println("==== back to repo ====")
	fmt.Println(emu.String())

	emu.SendText("exit\r")
	time.Sleep(300 * time.Millisecond)
}