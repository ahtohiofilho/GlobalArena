# SUEF — laboratório de realidade tática canônica / LAB-00

Status: experimental, opt-in, sem autorização de produção. 2026-12-10.

## Baseline e isolamento
- Repositório: ahtohiofilho/GlobalArena. A main não é o checkpoint ativo da cadeia GA-Next; não mover main nem branches existentes.
- Base imutável: R249C, PR #1033 (draft aberto), SHA `bb0f67060312eb4b8901ef22b3ed6e519020063f`. O laboratório não implica aprovação ou merge desse PR nem seleção de raio de visualização.
- Branch de integração experimental: `lab/suef-tactical-canonical`. Incrementos em branches próprias, PRs para ela. Worktree local separada. Sem alteração de esquema de persistência ou workflow neste incremento.
- Evidência CI no SHA base: workflow 48325204043 (hash multiplataforma, jobs 148378285586 Windows e 148378286029 Ubuntu, ambos success); workflow 48325203995 (focused, job 148378286624 Ubuntu, success). Três jobs observados. Não equivale a benchmark de jogabilidade ou a homologação de toda a cadeia.
- Referência anterior documentada no PR #1033: R249B, 377/377 testes. Não atribuir esse número ao SHA R249C sem evidência própria.

## Premissas aprovadas para investigar (não ativar)
- Região = agregação estratégica; tile = unidade física tática única. Fronteira regional não é obstáculo físico. Incidência compartilhada nunca duplica estado, propriedade ou produção.
- Um mundo físico comum à economia e às tropas; grafo econômico sintetiza caminhos físicos. A camada planetária é visualização/agregação, não novo kernel.
- Mundo maior não muda as regras locais; resolução tática determina extensão global e a resolução regional determina frequência de agregação. Comparar mesma malha física com agregações diferentes, sem regenerar terreno por causa delas.
- Jogabilidade local e legibilidade acima de proporções terrestres. G12/G96 referência de desenvolvimento, G8/G48 referência menor, outras combinações permitidas. G8/G96 e G12/G48 controles de independência.
- Preservar kernel econômico e funções existentes enquanto se avalia a substituição da fonte dos custos; incidência física de congestionamento e consolidação é hipótese a validar. Nenhuma ativação produtiva.
- Exploração e rotas físicas: investigar habilitação de conexão ao alcançar nó vizinho e cálculo usando terreno conhecido; não revelar caminho desconhecido. Avaliar artefatos de passagem obrigatória por centros.

## Decisões abertas / não canonizar exemplos
Praia como terreno independente, rio ocupando tiles, largura fluvial, floresta/montanha discreta, taxonomia, regras de transição, custos, algoritmos, formas de porto/ponte, anéis de visualização e funções de agregação são hipóteses de design a validar no ciclo pertinente. A lista não é um enum nem uma especificação obrigatória. Escolher a classificação com maior coerência interna, legibilidade, simplicidade e ROI; não impor categorias só porque foram citadas. Preservar a possibilidade de rios atravessarem livremente regiões. Não fixar escala em km.

## Sequência e gates
00: isolamento, inventário e baseline; 01: geometria/topologia e identidade independente; 02: terrenos; 03: hidrologia; 04: movimentação/exploração (Gate A: experiência tática); 05: conexão regional derivada; 06: infraestrutura física; 07: congestionamento/consolidação (Gate B: arquitetura e desempenho); 08: integração econômica; 09: homologação (Gate C: decisão de merge/descarte).
A sequência pode ser ajustada sem canonizar hipóteses. IA avançada, combate completo, indústria e arte final fora do escopo. Nenhuma mudança no kernel nesta etapa.

## Protocolo de baseline ainda pendente
Executar em ambiente local de referência, sem misturar a worktree de produção. Registrar SHA, seed, configuração, hardware, runtime, modo de build, civs, turnos, repetições e método de medição. Coletar tempo de geração, tempo de turno (mediana e cauda), memória, rotas, população, preços, produção e testes; comparar cenários equivalentes, não exigir igualdade econômica onde a geografia muda. Não inventar valores nem metas antes das medições. CI existente é evidência de regressão, não substituto para as medidas. Registrar resultados e comandos reproduzíveis antes de declarar LAB-00 homologado.

## Reversibilidade
Nenhum merge automático para produção. Se rejeitado, arquivar branch/telemetria e retomar exatamente o checkpoint base. Se aprovado, revisar diffs relativos ao checkpoint e integrar incrementos seletivamente na cadeia ativa (não presumir main atualizada). A interface logística e o provedor experimental são candidatos de desacoplamento, não contrato congelado; remover o legado somente em ciclo posterior aprovado.
