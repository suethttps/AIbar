# AIBar

Ícone na bandeja do Windows que mostra os limites de uso das suas IAs. Passe o mouse por cima para ver a sessão de 5 horas, a semana e quando cada limite reinicia.

O ícone é um robozinho: os olhos ficam verdes, amarelos a partir de 70% ou vermelhos a partir de 90%, conforme o limite mais gasto. Cinza significa que ainda não há dados.

- **Com leitura de limite:** Claude (Claude Code) e ChatGPT (Codex CLI), no Windows e no WSL.
- **Apenas detectadas:** Gemini CLI, GitHub Copilot, Cursor e opencode.
- A mesma assinatura usada no Windows e no WSL aparece em uma linha só.

## Instalar

Baixe o [AIBar-Setup.exe](https://github.com/suethttps/AIbar/releases/latest/download/AIBar-Setup.exe) e abra. Funciona no Windows 10 e 11 (64 bits) e não precisa de administrador.

O instalador não tem assinatura digital, então o Windows pode mostrar "O Windows protegeu o computador". Nesse caso, clique em **Mais informações** e em **Executar assim mesmo**.

Para remover, use **Configurações > Aplicativos**.

## Compilar pelo código

Não precisa instalar nada: usa o compilador C# que já vem no Windows.

```powershell
powershell -ExecutionPolicy Bypass -File .\compilar.ps1
.\AIBar.exe
```

No Windows 11, arraste o ícone da setinha **^** para perto do relógio. O botão direito tem **Atualizar agora**, **Iniciar com o Windows** e **Sair**.

## Privacidade

O app lê os logins que o Claude Code e o Codex já salvaram no computador e envia cada token apenas ao próprio provedor (`api.anthropic.com` e `chatgpt.com`). Ele não grava nem renova tokens: se aparecer "login vencido", abra a ferramenta correspondente.

## Limitações

- As consultas de uso não são documentadas oficialmente e podem mudar.
- Só lê distros do WSL que já estão ligadas, para não iniciá-las sozinho.
- Projeto independente, sem vínculo com a Anthropic ou a OpenAI.

## Releases

Cada mudança que chega na `main` (menos as que só mexem em `.md`) gera um instalador novo e uma release, pelo [GitHub Actions](.github/workflows/release.yml). Nos PRs, o instalador é criado e testado, mas não é publicado.
