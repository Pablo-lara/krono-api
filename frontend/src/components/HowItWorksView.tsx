interface HowItWorksViewProps {
    onBackToAnalyzer: () => void;
}

const STEPS = [
    {
        step: '01',
        title: 'Envie o currículo e a vaga',
        description:
            'Faça o upload do seu PDF (até 5 MB) e cole a descrição completa da vaga para comparar requisitos e palavras-chave.'
    },
    {
        step: '02',
        title: 'Diagnóstico e reescrita ATS',
        description:
            'A análise identifica aderência, lacunas críticas e reorganiza o currículo mantendo os fatos reais do seu histórico.'
    },
    {
        step: '03',
        title: 'Acesso por passe e exportação',
        description:
            'Com o passe ativo (15 ou 30 dias via Pix), o vencimento fica vinculado à sua conta e o PDF limpo fica pronto para envio.'
    }
];

export function HowItWorksView({ onBackToAnalyzer }: HowItWorksViewProps) {
    return (
        <section className= "mx-auto w-full max-w-5xl px-4 py-10" >
        <div className="mb-8 text-center" >
            <h2 className="text-2xl font-semibold tracking-tight text-slate-100" >
                Como o Krono funciona
                    </h2>
                    < p className = "mt-2 text-sm text-slate-400" >
                        Fluxo direto para alinhar seu currículo ao ATS e gerar um PDF pronto para candidatura.
        </p>
                            </div>

                            < div className = "grid gap-5 md:grid-cols-3" >
                            {
                                STEPS.map((item) => (
                                    <div
            key= { item.step }
            className = "rounded-xl border border-slate-800/90 bg-[#0b1320] p-6 text-center"
                                    >
                                    <span className="inline-block rounded-full border border-slate-700 px-3 py-1 text-xs font-medium text-slate-300" >
                                Etapa { item.step }
                                </span>
                                < h3 className = "mt-4 text-base font-semibold text-slate-100" >
                                { item.title }
                                </h3>
                                < p className = "mt-2 text-sm leading-relaxed text-slate-400" >
                                { item.description }
                                </p>
                                </div>
                                ))
                            }
                                </div>

                                < div className = "mt-8 flex justify-center" >
                                    <button
          type="button"
    onClick = { onBackToAnalyzer }
    className = "rounded-lg bg-[#1d4ed8] px-6 py-2.5 text-sm font-medium text-white transition hover:bg-[#1e40af]"
        >
        Voltar para análise
            </button>
            </div>
            </section>
  );
}