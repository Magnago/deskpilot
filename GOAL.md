# DeskPilot delivery goal

## DeskPilot 8.3.0

[Launch](release/DeskPilot-8.3.0/DeskPilot.exe) | [Windows x64](release/DeskPilot-8.3.0-Windows-x64.zip) | [Setup](release/DeskPilot-8.3.0/START-HERE.txt) | [Validation](release/VALIDATION-8.3.0.md) | [Activity](release/RUN-8.3.0.txt) | [Answers](release/ANSWERS-8.3.0.txt)

DeskPilot completed the original Disney request without help in all four release runs. One finished under 45 seconds. That run used an official starting ticket price and two on-site hotel tables. It gave less detail per park than the 8.2 reference. The fastest run with four separate peak ticket prices and two hotel tables took 58.75 seconds. The under-45 result is a best case, and full detail at that speed remains unproven.

The mean fell from the archived 64.12 s baseline to 53.49 s across four trials (16.6% less time). Average tokens including cache reads fell from 495,700 to 297,099 (40.1% less). The new build supports checked keyboard navigation, paired reading through a native wheel scroll, and recovery from an early ungrounded answer. It retains Terra Medium via Codex, Fast, Balanced and Hybrid vision.

## DeskPilot 8.2.0

[Launch](release/DeskPilot-8.2.0/DeskPilot.exe) | [Windows x64](release/DeskPilot-8.2.0-Windows-x64.zip) | [Setup](release/DeskPilot-8.2.0/START-HERE.txt) | [Validation](release/VALIDATION-8.2.0.md) | [Activity](release/RUN-8.2.0.txt)

The goal was to get closer to human and Skydive speed while retaining Terra Medium via the Codex subscription, Hybrid vision, native Windows input and result verification. Tested all five improvement areas. Streaming now starts eligible cursor approaches while further commands arrive. Actual button presses and key input wait for the completed plan. Desktop video stays local and Terra receives selected frames. Codex Fast is the startup preference and may use more allowance. Use End session, then Settings > Inference > Standard to conserve allowance.

The three Chrome tasks averaged 24.88 seconds on Fast against the archived 36.74 seconds on 8.1.4. Standard took 27.54 seconds. All nine browser answers and the mouse-only Calculator task passed. The five measured Calculator click intervals averaged 285 ms. These results do not establish a human or Skydive speed comparison.

## DeskPilot 8.1.4

[Launch](release/DeskPilot-8.1.4/DeskPilot.exe) | [Windows x64](release/DeskPilot-8.1.4-Windows-x64.zip) | [Setup](release/DeskPilot-8.1.4/START-HERE.txt) | [Validation](release/VALIDATION-8.1.4.md) | [Activity](release/RUN-8.1.4.txt)

Target at least twice the wheel speed and 20% less total time on matched tasks while keeping Terra Medium, Hybrid vision and verified completion. All three fixed browser requests passed on both builds. Total time fell from 46.30 to 36.74 seconds. Median wheel readiness was 376 ms against an estimated baseline of at least 1,697 ms. See validation for sample limits, the slower individual task, editor checks and travel research.

## 8.1.2 · Confiabilidade entre janelas

DeskPilot Windows após 8.1.1. Garantir uma única instância atual, testar com Terra Medium e Hybrid em sites e apps reais sem roteiros no produto, reproduzir e corrigir falhas gerais de navegação, contexto e execução. Usar como critério verificável de confiabilidade uma rodada final de pelo menos seis pedidos variados e consecutivos conferidos na interface, em pelo menos dois sites e dois aplicativos locais, com continuação e transferência entre contextos, sem intervenção durante o pedido, sem confirmação rotineira nem falso sucesso. Medir tempo, tokens, falhas e recuperação, executar regressões, entregar correções e deixar a versão testada aberta. Registrar limites frente ao Skydive, sem presumir paridade sem comparação controlada.

**Resultado** A 8.1.1 completou seis pedidos e recusou uma edição delimitada. A correção foi validada em sete pedidos consecutivos na 8.1.2. [Relatório](release/VALIDATION-8.1.2.md) | [Registros](release/RUN-8.1.2.txt) | [Pacote](release/DeskPilot-8.1.2-Windows-x64.zip)

## 8.1 · Um único agente visual

DeskPilot 8.1 Windows por texto com GPT-6.1 Terra Medium e Hybrid. Substituir no produto os roteiros por tarefa, site ou aplicativo e o roteamento especializado por um ciclo visual geral. Terra observa, planeja e revê o resultado. O executor fornece mouse e teclado reais, atalhos, ações em lote com interrupção por mudança, observação local, região ampliada e guia a pedido. Manter sessão e mudança de direção, pausa e parada, proteção de dados e operações sensíveis. Testar em aplicativos e sites reais com pedidos sem passos prescritos, medir velocidade e tokens, documentar limites e entregar versão verificável.

**Entrega 8.1.0** [Pacote](release/DeskPilot-8.1.0-Windows-x64.zip) | [Resultados e limites](release/VALIDATION-8.1.0.md) | [Atividade](release/RUN-8.1.0.txt)

O mesmo ciclo visual concluiu cinco pedidos na rodada final em 92,43 s com 247.404 tokens, incluindo 197.935 de cache. O pedido com planilha e slide levou 44,03 s contra 35,01 s na 8.0. A amostra ainda limita conclusões sobre desempenho e generalização.

## 8.0 · Autonomia entre aplicativos

DeskPilot 8.0 para Windows, Terra Medium + Hybrid, por texto. Aproximar o comportamento dos vídeos com planejamento geral, sem roteiro por site ou tarefa. Testar em aplicativos e sites reais as capacidades de manter contexto e transferir um recorte, ajustar a orientação visual a pedido, mudar de ideia e desfazer a última alteração, pesquisar e levar evidências a tabela, gráfico e apresentação. Verificar o destino, recuperação e autonomia sem aprovações rotineiras, preservar dados do usuário e limites sensíveis. Medir tempo, consumo e sucesso, entregar versão e evidências, distinguindo lacunas de resultados demonstrados.

[Referências e critérios](release/SKYDIVE-REFERENCIAS-7.8.7.md)

**8.0.0 entregue** · [Validação e lacunas](release/VALIDATION-8.0.0.md) · [Execuções reais](release/RUN-8.0.0.txt) · [Pacote Windows x64](release/DeskPilot-8.0.0-Windows-x64.zip). Testes por capacidade em Chrome, Word, Excel e PowerPoint com rascunhos temporários.

## 7.8.7 · Pesquisa adaptativa

Usar o objetivo e os resultados observados para escolher a próxima ação. Remover o roteiro de viagem. Validado com Terra Medium em cenários controlados, mantendo o pedido e invertendo a disponibilidade. [Resultados e limites](release/VALIDATION-7.8.7.md).

## 7.8.6 · Pesquisa sem perguntas iniciais

Comparar o comportamento visível do Skydive com o DeskPilot usando o mesmo pedido de passagem Ottawa–São Paulo. Iniciar a pesquisa em Auto com preferências flexíveis, sem janelas de aprovação por etapa, e preservar resultados se a janela mudar.

Concluído no escopo observado. Terra Medium com visão Hybrid iniciou sozinho nos testes de passagens e SSDs. As duas comparações foram parciais. O teste não comprovou menor tarifa total, equivalência de velocidade ou acesso à resposta final do Skydive. [Comparação e limites](release/VALIDATION-7.8.6.md) · [Observações](release/OBSERVATIONS-7.8.6.txt) · [Execuções](release/RUN-7.8.6.txt).

## DeskPilot 7.8.3 — validar a autonomia do GPT-6.1 Terra Medium via Codex com visão Hybrid e entrada nativa no Chrome normal, mantendo Haiku disponível. Completar sem ajuda o pedido original da Unity Store, comparando animações com evidências e avaliações quando disponíveis, e mais duas tarefas em sites reais de outros tipos. Não usar caminhos, termos de busca ou cliques específicos de cada site no código. Medir resultados, tempo e tokens, preservar os controles de segurança e entregar a versão testada.

Concluído no escopo dos testes em janelas reais. Terra Medium concluiu os três pedidos e um quarto combinando duas consultas em uma sessão limpa, sem aprovações ou indicação dos controles pelo operador. O teste da loja não confirmou conjuntos específicos para todas as armas. Não há garantia de generalização para qualquer site. [Resultados, falhas e limites](release/VALIDATION-7.8.3.md).

## 7.8 · Contexto da janela ativa

DeskPilot 7.8: reconhecer a janela do Windows em primeiro plano antes de um pedido, usar seu contexto automaticamente em tarefas pertinentes com Haiku e visão Hybrid, evitar seleções e aprovações repetitivas para uso rotineiro, manter proteções contra foco incorreto, credenciais e ações sensíveis, testar em aplicativos reais e entregar a versão verificada.

Implementado e validado no DeskPilot 7.8. Quatro pedidos em uma sessão com Haiku e Hybrid, em três aplicativos do Windows, incluindo um fora do catálogo. Os testes cobrem leitura e navegação rotineira. A compatibilidade depende da janela. [Relatório e limites](release/VALIDATION-7.8.md).

## 7.7.1 · Current browser context

Use the browser active before the user entered the prompt as a candidate for current-page requests. Require a reviewed connection for a new tab. Keep authentication manual and check window ownership, selected tab and page identity. [Validation](release/VALIDATION-7.7.1.md).

## 7.7 · Floating prompt

Use a compact top-center bar, expandable conversation, separate activity view, settings and matching on-screen guides. Preserve the Haiku and Hybrid workflow, review requirements and single-instance behavior. See [UI validation](release/VALIDATION-7.7.md).

## Version 7.6 · Human interaction speed

The user considers the current speed sufficient and requested bug fixes and correct task execution only. Do not run new speed-optimization rounds without a new request. Preserve existing benchmark evidence. No across-the-board human speed claim was established.

## 7.6y · Desktop shortcuts

Let Haiku choose shortcuts and visible controls from the user's goal and the current app. Preserve native input, window identity, consent and verification. Use the selected-window worker for desktop actions. A region capture is one use of this capability. Keep web-worker and shell restrictions intact. See [checks and limitations](release/VALIDATION-7.6y.md).

## 7.6x · Reliability

The workspace now has one instance per interactive user, shared across builds with this fix. Classic and evaluation modes have their own slots. Run interactive evaluations with lab/Test-DeskPilotWindow.ps1 and verify the process set after every run. Never discard drafts. The planner distinguishes analysis of a screenshot from creating and pasting a region. See [the reliability checks](release/VALIDATION-7.6x.md).

## 7.6w · Previous benchmark work

[7.6w results](release/VALIDATION-7.6w.md) record three correct real documentation answers in 40.49 s, 12 calls and 37,316 tokens. The two matched r questions went from 35.18 s / 85,955 tokens to 20.10 s / 21,240 tokens. The three-question run was slower than u. Six compact choices had a 498.5 ms median, six clicks a 452 ms median, and six action intervals a 2,333.5 ms mean. Both Windows app answers passed but slowed down. The separate [screen comparison](release/compare-screens-7.6v.html) obtained 7/8 with Haiku, 30,979 tokens, no human trials. Preserve v's two strict Python misses and the screen miss. Keep 7.6p as the broad reference. No human component claim is supported.

Previous benchmark follow-up ideas included isolating the longer Windows delays. Calculator's first five move-to-click intervals were 155–248 ms, followed by six at 655–724 ms. Measure pointer travel, Windows UI Automation hit testing, focus checks, scheduling and overlay costs separately before tuning. Diagnose why w rejected the first index entry and required two full PostgreSQL reads using non-content timing and reason codes. Avoid extra retests of unchanged workers. Preserve all the evaluation gates below.

[7.6r results](release/VALIDATION-7.6r.md) record 6/7 on the first pass in 74.28 s and 48,605 tokens. The GNU browser stayed blank. With a separately initiated retry all seven destinations were reached in 81.52 s and 58,314 tokens over eight attempts. Keep p as the reference build. In r the median move to click was 362 ms, wheel spacing 561.5 ms, compact choice 669.5 ms, heading 518.5 ms and mean browser interval 1,352.5 ms. The 6/6 bounded replay saved 17.4% of tokens and added 491 ms. The earlier 5/6 replay stays in the report. The r general planner answered both extra questions correctly, but the PostgreSQL lookup cost 55,737 tokens across nine calls and overscrolled a visible chapter. The r package and all 24 files were verified.

At r the next step was to reduce the general planner's extra scroll and image requests on evidence questions, preserve every page and permission check, and measure against the r3pg and r3sq logs. Investigate reusing the safe visible-link route until the relevant document is found, then switch to the full reader for the actual question. Never substitute a heading or contents entry for requested evidence. The whole-task timer cannot supply matched human component timings. Instrument component comparisons without capturing global input or claiming a human result without a participant.

[7.6p results](release/VALIDATION-7.6p.md) verify 7/7 live in 73.90 seconds with 61,962 reported tokens and 8/8 archived in 217.756 seconds with 158,897 tokens. The archive achieved 5.23× successful historical median throughput. All 15 live moves ended in a click within 500 ms. Repeated live scroll (654 ms median), compact choice (817 ms), heading response (684 ms) and mean navigation interval (1,372.5 ms) still missed. The 7.6p comparison page includes a local stopwatch. No matched human live trial was recorded. Preserve these scores and the 190,979-token development miss. The next work should reduce image context growth on broad fallback paths while retaining the user session, shorten waits for freshly verified choices and address scroll timing without replaying unconfirmed actions.

[7.6n results](release/VALIDATION-7.6n.md) verify 7/7 live in 72.04 seconds with 69,691 tokens. The archive scored 7/8 in 216.012 seconds. Move to click was 364 ms median. Repeated scroll 543 ms, choice 554 ms, heading 540 ms and mean browser interval 1,410.5 ms remain above goal. The speed advantage on comparable human components has not been demonstrated.

[7.6l results](release/VALIDATION-7.6l.md) show 7/7 live in 80.70 seconds with 57,466 tokens and 7/8 archived in 230.937 seconds. The new archive miss was a failed target confirmation on a long page. Retain all dispatch checks. Instrument exactly why a target fails after scrolling. Address large-document inspection latency and the cost of click-to-click gaps. No complete human component comparison exists.

[7.6k results](release/VALIDATION-7.6k.md) cover two live rounds at 7/7 in 75.07 seconds for j and 6/7 in 83.04 seconds for k. The k archive round reached eight goals and verified seven paths. Exclude irrelevant footer detours, revalidate targets after in-page changes, and shorten the non-model part of navigation. Even crediting all intermediate model time in j leaves 1,134 ms per gap. Keep the strict accuracy and human evidence requirements.

[7.6e results](release/VALIDATION-7.6e.md) cover 7/7 verified live destinations and headings, 85.01 s, 69,875 tokens, and 8/8 for the revised archived worker at 5.76× historical median throughput. The updated visual check now verifies the DLL hash. Movement to click met the median checkpoint. Repeated scroll was 582 ms, compact heading response 631.5 ms, new choices 788.5 ms and mean navigation interval 1,685.4 ms. Screen label checks took 1.31 and 1.27 s. Keep the goal open. Further work should focus on heavy page scans, model response time, and preventing costly full inspection after narrow response errors. Compare with independent human measurements and unseen tasks before generalizing.

Earlier 7.6 round. [Evaluation results](release/VALIDATION-7.6.md) include all misses. The last two archive passes verified 8/8 at 5.40× the median reference. The live round verified 6/7 with a GNU network failure. Notepad reached 367.8 verified WPM. Live movement to click was 397 ms median, down-to-down 769 ms, heading response 549 ms, fresh choice 834 ms and mean navigation interval 1,527 ms. Offscreen article selections took longer despite quicker wheel events. Further work needs to reduce the time to reach an actual target, reduce repeated model work, and measure comparable human component timings. Keep the goal open.

Compare real, supervised Haiku subscription tasks using Hybrid vision and Balanced native input. Keep the seven original public lookups, the large live article, four named-article trials in both orders, Windows Calculator, a text editor and visual reading/decision checks. Track all failures and all available token counts. A wrong fast answer fails. No hardcoded website routes, hidden browser actions, cached answers or reduced focus, credential, confirmation and stop checks.

Measure move-start to button dispatch (≤500 ms), repeated scroll intervals (≤300 ms), fresh screen interpretation and next-choice latency (each ≤500 ms), verified typing (≥200 WPM, five characters per word), and mean browser navigation intervals (≤750 ms). Include loading and verification in wall time. Keep first/last action costs distinct from inter-event time. Preserve 7/7 live evidence and 8/8 archive accuracy and ≥2× the published successful median-human task throughput. Real screen understanding and human comparisons need independent evidence, never count a local UI lookup as model comprehension.

## Version 7.5 · Twice as many correct tasks per minute

Completed for the defined named-article benchmark. Both passes verified 4/4, taking 111.488 and 113.687 seconds. Across 8/8 tasks this was 5.06× the median-human reference. All seven historical live website answers matched. See [results](release/VALIDATION-7.5.md) and [reproduction](lab/README-7.5.md). No general desktop or personal speed ratio has been established.

Protocol selected before running the agent. Preserve Haiku, Hybrid, visible native input and all review boundaries. Use all source/target pairs with at least 500 successful human runs in Stanford SNAP Wikispeedia (Asteroid to Viking, Brain to Telephone, Theatre to Zebra, Pyramid to Bean). From the starting page follow links to the exact named article. No human paths, graph lookups, search, supplied intermediate hints or URL jumps. Render the original HTML in an isolated browser. Include startup of the reader and model, time through verification, and all failed tasks. Clock limit 90 seconds per task, timeouts count at full budget. Require 4/4 exact destinations on the final build. Human reference = sum of per-task median times of successful humans (569.5 s), retaining fast runs and excluding human failures from time. For four successes, the total must be at most 284.75 s. Also report human failures and faster-human sensitivity. Keep development results separate, repeat the fixed set to assess variability and run independent live public website checks. Do not extrapolate to general PC use.

## Version 7.4 · Shorter pauses between actions

Completed. Overlap Haiku decisions with local, read-only browser work. Retain fresh input checks and Hybrid live vision. Compare autonomous tasks on real websites with the 7.3 timing build. Seven matched tasks finished in 88.58 seconds versus 101.83 seconds. [Results and limitations](release/VALIDATION-7.4.md).

## Version 7.3 · Faster browser inspection and page loading

Keep Haiku and Hybrid live vision, reduce repeated inspection and wait time, retain fresh safety checks and verify autonomous navigation against published 7.2. Completed on eight matched public sites. [Results, timing definitions and limitations](release/VALIDATION-7.3.md).

## Version 7.2 · Faster autonomous navigation

Completed. Keep Haiku and Hybrid live vision. Compare 7.2 with published 7.1 using identical requests on real websites without specifying links or clicks. Measure elapsed time, verified answers, calls and reported tokens. Preserve action checks. [Ten-site comparison, raw sessions and release evidence](release/VALIDATION-7.2.md).

## Version 7.1 · Less time waiting for Haiku

Keep Hybrid live vision enabled. Reduce unnecessary planning, duplicate answers and browser waits. Verify the 7.1 build against release 6.5 using live public sites and real Windows applications, recording task time, calls, tokens and correctness. Completed with two matched rounds, a separate open-ended navigation check and a visual retest. [Results](release/VALIDATION-7.1.md).

## Version 7.0 · Live vision

Delivered local Windows video capture, individual frames, a temporal contact sheet and adaptive Hybrid vision using Haiku. Compared against the published 6.5 app in 24 end-to-end tasks and 16 visual checks. [Results, costs and limitations](release/VALIDATION-7.0.md).

## Versions 5.9 through 6.5

Combine predictive navigation, adaptive screenshots, compact context, comparison research with time limits, managed tabs and application handoffs, bounded recovery and stricter checks for untrusted instructions. Keep visible Windows input and Haiku. Voice is deferred. [Validation and benchmarks](release/VALIDATION-6.5.md).

## Version 5.8 · Live browser checks, parallel planning and prediction

During browser tasks sample approved page regions locally and overlap Haiku prediction with browser setup. Validate each prediction against the current page before visible Windows input. Measure time and token use on real sites. [Live results](release/VALIDATION-5.8.md).

## Version 5.7 · Grouped actions

[Short action sequences and timing](release/VALIDATION-5.7.md).

## Version 5.6 · Chosen Chrome tab and comparisons

Use the existing Chrome login in a tab chosen through a local preview. Keep native input and interruption, stop on tab substitution, and let Haiku retain checked quotes while comparing options. [Validation and limitations](release/VALIDATION-5.6.md).

## Version 5.5 · General browser navigation

Use Haiku to operate public HTTPS sites beyond the four private reader collections in a visible Edge or Chrome window. Verify real Windows typing, clicking, scrolling, follow-ups, interruption and review. [Evidence and limitations](release/VALIDATION-5.5.md).

## Version 5.0 through 5.4 · Text-first Haiku assistant

- 5.0  Adaptive planning, step progress and verified results
- 5.1  Local observation during model decisions, bounded conversation context and latency measurements
- 5.2  Multiple attached Windows apps, private reading tabs and reviewed handoffs
- 5.3  Bounded recovery, permission checks and protection against duplicate input
- 5.4  Pause, resume, replacement requests, and numbered visual guides

[Evidence and limitations](release/VALIDATION-5.4.md). Voice is deferred.

## Version 4.1 · Application launching and routine navigation

Open supported applications by name. Verify the foreground application and let Haiku navigate ordinary controls without per-click prompts. Require review for sensitive actions and uncertain targets. [Live Windows tests, review checks and coverage limits](release/VALIDATION-4.1.md).

## Version 4.0 · One conversational agent

Accept free-form requests and let Haiku choose actions, inspect outcomes and follow up. Keep one conversation, isolate visual tasks and review sensitive input. Verify Windows input, cross-application work, browser tabs, clarification, cancellation and usage. [Measured results and remaining gaps](release/VALIDATION-4.0.md).

## Version 3.2 · session continuity and response time

Delivered and tested in [DeskPilot 3.2](release/VALIDACAO-3.2.md).

Keep one Claude session across observations and follow-up requests, starting with Start session and ending with Stop session or application exit. Start clean on the next launch. Preserve per-request limits, Esc, isolated reading, visible input and source checks. Measure time spent on model calls and page transitions for the same query before and after optimization. Keep the site-facing automated-reader identification.

## Version 3 · autonomous public reading

Version 3.1 adds a shared cancellation deadline for the browser, model calls and pointer movement. See the [usage limit tests and real-site recordings](release/VALIDACAO-3.1.md).

Browse uses successive Haiku observations to choose visible links, scroll and report a cited answer within the selected public collection. The Windows pointer and the on-screen guidance remain visible. The client identifies itself as an automated reader. It does not disguise automation or bypass site controls. See [real-site checks and limitations](release/VALIDACAO-3.md).

## Version 2 · local desktop workflows

Deliver a Windows desktop assistant with text instructions, native input, selected-window visual guidance, on-screen arrows, highlights and captions. Use the existing Claude Code subscription with Haiku by default. Support a separately selected Anthropic API key and an offline example. No browser extension, microphone or background desktop recording.

## Acceptance checks

- Confirm real Haiku text and image round trips using synthetic inputs and no model tools.
- Exercise the API adapter with isolated HTTP tests. Explicitly report whether a live key was available.
- Show the instruction, destination and planned work before execution. Keep untrusted screenshot responses separate from executable plans.
- Check focus, stop behavior, wrong-window protection, typed output, numeric results, annotation placement and cleanup.
- Real input is for explicitly supported local tasks, including two Browser Lab practice pages. Other sites use visual guidance. No evasion, credential automation, unattended submissions or arbitrary shell commands.
- Measure the Balanced preset against the previous visible demo and verify two browser recordings.
- Ship a tested Windows build with documentation, repeatable checks and a record of known limitations. Do not claim that finite tests prove zero bugs.

The scoped Windows release is complete. See [validation and limits](release/VALIDACAO.md). Open-ended desktop work remains outside the tested workflows.
