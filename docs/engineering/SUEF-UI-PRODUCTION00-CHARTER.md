# UI-PRODUCTION-00 — Encerramento ECON-GROWTH e abertura do ciclo de UI/UX

**Decisão de direção — 2026-12-30.** Baseline: [ECON-GROWTH-35 / PR #2056](https://github.com/ahtohiofilho/GlobalArena/pull/2056), head `59590b329873f47e6aefd7445fc3c57cca9fa81d`. Esta é uma transição de roadmap, não uma declaração de que todos os subsistemas econômicos estão definitivamente homologados ou de que a pilha foi integrada à branch principal.

## 1. Closeout de ECON-GROWTH

Encerrar a expansão autônoma do ciclo. Preservar o patrimônio técnico e os testes estruturais: gênese sem capital monetário, cultivo inicial, aquisição orgânica de trabalhadores, ordens individuais e publicação atômica, construção e financiamento discretos, trabalho persistente, estradas, especialização, prospecção, produção primária, alimentação individual, leitura financeira e comercialização aceita. Não alterar leis econômicas, controles ou dados canônicos neste PR.

Evidência da baseline: os quatro workflows do head acima concluíram com sucesso. O smoke real G48 verificou o demonstrativo de receitas e manutenção em madeira e pedra; o G96 preservou os quatro hashes de referência (turnos 0–3) e a identidade visual. Os workflows explicitamente dispensados pelo plano de CI não equivalem a testes executados. A validação manual integrada, persistência e acabamento de produção continuam abertas. A execução de madeira e pedra, por exemplo, demonstra capacidade operacional, não rentabilidade garantida.

A economia volta a receber alterações quando houver:
- defeito estrutural demonstrado;
- lacuna funcional indispensável para a operação do jogador;
- necessidade arquitetural ou de desempenho comprovada.

Uma escolha ruim, perda de dinheiro, escassez, degeneração ou colapso emergente não são por si só defeitos. Não transformar testes de engenharia em busca de estratégias vencedoras.

## 2. UI-PRODUCTION — método de trabalho

A experiência humana real no Manual Lab dirige a sequência de incrementos. Não exigir uma auditoria exaustiva, um projeto visual completo ou uma sequência rígida de módulos antes de jogar.

1. **Jogar:** o responsável pelo produto utiliza livremente a versão de referência e registra fricções, informações ausentes, ações excessivamente trabalhosas ou inconsistências. Seed, turno, modo, ação, captura e log são úteis quando disponíveis; não são formulário obrigatório.
2. **Triar:** distinguir falta de informação, interação, apresentação, desempenho, capacidade existente não exposta e defeito de simulação. Uma hipótese de solução não é automaticamente especificação de implementação.
3. **Projetar:** consultar os contratos e componentes realmente existentes apenas na extensão necessária. Propor solução simples, coerente e reutilizável. Registrar escolhas de design, alternativas e riscos; evitar indicadores ou controles redundantes.
4. **Implementar:** produzir pequenos PRs empilhados sobre baseline qualificada. Evoluir padrões compartilhados na medida em que necessidades reais se repetem. Sem alterações cosméticas indiscriminadas.
5. **Qualificar:** revisar plano de testes para cada head, com escopo proporcional. Verificar contratos, estados, entradas, fidelidade, visibilidade, regressões e custo; nunca exigir lucro, sobrevivência ou jogadas vencedoras. Manter evidência estrutural já consolidada.
6. **Devolver ao jogo:** disponibilizar branch, link, parâmetros de reprodução e limitações. A sessão seguinte reavalia a utilidade da solução e identifica a próxima necessidade. CI verde não substitui homologação humana. Não presumir que uma nova branch possa carregar a partida anterior sem contrato de persistência validado.

A ausência de uma demanda manual não impede a identificação independente de defeitos reais ou de uma melhoria transversal com ROI claro. Mudanças importantes de arquitetura ou direção de produto são discutidas antes de se tornarem compromisso.

## 3. Guardrails permanentes

- Mapa como superfície primária de interação. HUD contextual, overlays, inspeção direta e poucos cliques; painéis fixos apenas quando justificados.
- G96 é a autoridade física tática; G12 é a visão estratégica independente e a fronteira de encapsulação provincial, não nova autoridade econômica. Eletricidade permanece na malha física fina.
- Informações derivadas de fontes autorizadas e conhecidas pela civilização. Não revelar dados ocultos nem criar um segundo solver na interface.
- Distinguir referência natural, capacidade instalada, estimativa, ordem preparada, ordem publicada e resultado aceito. Identificar turno e unidades quando material. Ausência de observação não equivale a zero.
- Baixo custo computacional: leitura sob demanda, cache/invalidação por revisão e contexto, evitar consultas ao kernel a cada frame ou hover, medir alterações relevantes. Priorizar simulação e fisicalidade sobre sofisticação gráfica.
- Informação para a decisão, não prescrição de estratégia. Manter autonomia do jogador; nenhuma compensação econômica para mascarar decisões ruins.
- Estrutura visual orientada à produção desde já, com refinamento artístico posterior. Reutilizar componentes e consolidar linguagem visual progressivamente.

## 4. Backlog orientador (não cronograma rígido)

| Frente | Resultado desejado |
| --- | --- |
| Geografia e recursos | Terrenos conhecidos inspecionáveis; potencial natural, capital e condições logísticas distinguíveis. |
| Mercado e finanças | Oferta, demanda, preços, consumo, necessidades não atendidas, frete, receitas e despesas conforme dados autorizados existentes. |
| Trabalhadores e ordens | Atividade, eficiência, consumo, deslocamento, estado da ordem e execução com interação direta. |
| Patrimônio | Níveis, capital sobrevivente, manutenção, capacidade e projetos; representação do ativo independente da mão de obra. |
| Visão estratégica | Diagnóstico provincial G12 e intervenção tática G96 com navegação coerente; fluxos e gargalos. |
| Integração civil | Expor capacidades industriais, energéticas, logísticas e minerais existentes; reavaliar gerenciador provincial e seleção manual de culturas antes de restaurar soluções antigas. |

O backlog pode ser reordenado, refinado e cruzado conforme necessidades observadas. Não é autorização para implementar todas as telas de uma vez. Preservar também monitoramento de worldgen, otimizações comprovadas, persistência, identidade visual, infraestrutura procedural e sprites. Reintegração militar, diplomacia e IA definitiva permanecem no roadmap maior; não antecipar a IA em detrimento da jogabilidade civil.

## 5. Política de homologação por PR

- Identificar head/base e diff efetivo antes de declarar testes.
- Selecionar os testes que exercitam o contrato alterado. Evitar repetir jornadas econômicas longas sem relação com a mudança; manter regressões necessárias e gates explícitos.
- Testar entradas válidas/inválidas, execução, conservação, contabilidade, determinismo, isolamento, leitura correta, desempenho e integridade de ordens, conforme o impacto.
- Não usar retorno financeiro, eficiência positiva universal, duração de sobrevivência ou uma sequência estratégica particular como critério genérico de aceitação. Cenários controlados são ferramentas para testar capacidades específicas e invariantes; resultados legítimos negativos são permitidos.
- Registrar CI executado versus dispensado, resultados reais, limitações e homologação manual pendente. Não alterar os gates de CI para obter aprovação artificial.

## 6. Primeira sessão manual

Usar o Manual Lab existente, sem novo launcher. Branch deste ciclo: `rec/suef-ui-production00-closeout` (mesmo executável da baseline #2056). Modo sugerido: Economia G96/G12; GeologicalHistory, perfil E (selecionado pelo launcher nesse modo/modelo), sete civilizações e seed 920218352, que já consta da regressão G96. Seed e composição são referência de reprodução, não restrição à partida humana. Iniciar a partir do turno zero e jogar naturalmente. M alterna visões, E publica turno, seleção e comandos contextuais seguem a interface existente. Não é necessário seguir o roteiro de investimento dos testes.

O próximo incremento funcional será definido pela primeira necessidade concreta observada. Nenhuma interface nova, regra de simulação, configuração de jogo ou implementação de persistência é introduzida por este documento.
