import { useEffect, useState } from 'react';
import { GoogleLogin } from '@react-oauth/google';
import { HowItWorksView } from './components/HowItWorksView';
import { PixCheckoutModal } from './components/PixCheckoutModal';
import {
    downloadResumePdf,
    fetchAnalysisStatus,
    fetchMyAccess,
} from './services/kronoApi';
import type { UserAccessResponse } from './services/kronoApi';

const API_BASE = (import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5283').replace(
    /\/+$/,
    ''
);
const TOKEN_STORAGE_KEY = 'krono_google_id_token';

interface AnalysisResult {
    analysisId: string;
    atsScore?: number;
    summaryPreview?: string;
    fullReport?: string;
    matchedKeywords: string[];
    missingKeywords: string[];
    rewrittenBullets: string[];
    risks: string[];
}

function toStringArray(value: unknown): string[] {
    if (!Array.isArray(value)) return [];
    return value
        .map((item) => (typeof item === 'string' ? item.trim() : ''))
        .filter((item) => item.length > 0);
}

export default function App() {
    const [activeTab, setActiveTab] = useState<'analyzer' | 'how-it-works'>('analyzer');

    const [idToken, setIdToken] = useState<string | null>(() =>
        sessionStorage.getItem(TOKEN_STORAGE_KEY)
    );
    const [access, setAccess] = useState<UserAccessResponse | null>(null);

    const [resumeFile, setResumeFile] = useState<File | null>(null);
    const [jobDescription, setJobDescription] = useState('');
    const [analyzing, setAnalyzing] = useState(false);
    const [analysis, setAnalysis] = useState<AnalysisResult | null>(null);

    const [isUnlocked, setIsUnlocked] = useState(false);
    const [checkoutOpen, setCheckoutOpen] = useState(false);
    const [downloading, setDownloading] = useState(false);
    const [feedback, setFeedback] = useState<string | null>(null);

    useEffect(() => {
        if (!idToken) {
            setAccess(null);
            setIsUnlocked(false);
            return;
        }

        let cancelled = false;
        (async () => {
            try {
                const myAccess = await fetchMyAccess(idToken);
                if (cancelled) return;
                setAccess(myAccess);
                setIsUnlocked(myAccess.hasActivePass);
            } catch {
                if (!cancelled) setFeedback('Não foi possível validar sua sessão.');
            }
        })();

        return () => {
            cancelled = true;
        };
    }, [idToken]);

    useEffect(() => {
        if (!idToken || !analysis?.analysisId) return;

        let cancelled = false;
        (async () => {
            try {
                const status = await fetchAnalysisStatus(idToken, analysis.analysisId);
                if (!cancelled && status.isUnlocked) {
                    setIsUnlocked(true);
                }
            } catch {
                // mantém estado atual
            }
        })();

        return () => {
            cancelled = true;
        };
    }, [idToken, analysis?.analysisId]);

    function handleFileChange(e: React.ChangeEvent<HTMLInputElement>) {
        const file = e.target.files?.[0] ?? null;
        if (!file) {
            setResumeFile(null);
            return;
        }

        const isPdf =
            file.type === 'application/pdf' || file.name.toLowerCase().endsWith('.pdf');
        if (!isPdf) {
            setResumeFile(null);
            setFeedback('Envie um arquivo PDF válido.');
            return;
        }

        setFeedback(null);
        setResumeFile(file);
    }

    async function handleAnalyze(e: React.FormEvent) {
        e.preventDefault();
        if (!resumeFile) {
            setFeedback('Selecione o PDF do seu currículo para testar.');
            return;
        }

        const trimmedJob = jobDescription.trim();
        if (trimmedJob.length < 30) {
            setFeedback('Cole uma descrição de vaga com pelo menos 30 caracteres.');
            return;
        }

        setAnalyzing(true);
        setFeedback(null);

        try {
            const formData = new FormData();
            formData.append('resume', resumeFile);
            formData.append('jobDescription', trimmedJob);

            const headers: HeadersInit = {};
            if (idToken) headers.Authorization = `Bearer ${idToken}`;

            const res = await fetch(`${API_BASE}/api/analyze`, {
                method: 'POST',
                headers,
                body: formData,
            });

            const data = await res.json().catch(() => ({}));
            if (!res.ok) {
                throw new Error(data.error ?? 'Não foi possível analisar o PDF.');
            }

            const id = data.analysisId ?? data.id ?? '';
            const matchedKeywords = toStringArray(
                data.matchedKeywords ?? data.pontosFortes ?? data.keywordsPresent
            );
            const missingKeywords = toStringArray(
                data.missingKeywords ?? data.palavrasChaveFaltantes ?? data.keywordsMissing
            );
            const rewrittenBullets = toStringArray(
                data.rewrittenBullets ?? data.melhoriasSugeridas ?? data.bulletsReescritos
            );
            const risks = toStringArray(
                data.risks ?? data.riscosFormatacao ?? data.alerts
            );

            setAnalysis({
                analysisId: id,
                atsScore: data.atsScore ?? data.score ?? 74,
                summaryPreview:
                    data.summaryPreview ??
                    'Diagnóstico inicial concluído: revise o alinhamento de stack, métricas de impacto e aderência ATS.',
                fullReport:
                    data.fullReport ??
                    'Relatório detalhado com gap de palavras-chave, reescrita orientada a impacto e preparação para exportação em PDF.',
                matchedKeywords,
                missingKeywords,
                rewrittenBullets,
                risks,
            });
        } catch (err) {
            setFeedback(err instanceof Error ? err.message : 'Erro ao analisar o PDF.');
        } finally {
            setAnalyzing(false);
        }
    }

    function handleUnlockClick() {
        if (!idToken) {
            setFeedback('Entre com o Google no canto superior direito para gerar o Pix.');
            return;
        }
        setFeedback(null);
        setCheckoutOpen(true);
    }

    async function handleDownloadPdf() {
        if (!idToken || !analysis?.analysisId) return;
        setDownloading(true);
        setFeedback(null);
        try {
            await downloadResumePdf(idToken, analysis.analysisId);
        } catch (err) {
            setFeedback(err instanceof Error ? err.message : 'Falha ao baixar o PDF.');
        } finally {
            setDownloading(false);
        }
    }

    function handleLogout() {
        sessionStorage.removeItem(TOKEN_STORAGE_KEY);
        setIdToken(null);
        setAccess(null);
        setIsUnlocked(false);
    }

    const formattedExpiry = access?.expiresAt
        ? new Date(access.expiresAt).toLocaleDateString('pt-BR')
        : null;

    return (
        <div className= "min-h-screen w-full bg-[#070d19] text-slate-100" >
        <header className="w-full border-b border-slate-800/80 bg-[#0b1324]" >
            <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-4 px-6 py-4" >
                <button
                        type="button"
    onClick = {() => setActiveTab('analyzer')
}
className = "text-left"
    >
    <h1 className="text-2xl font-bold tracking-tight text-white" > Krono </h1>
        < p className = "text-xs text-slate-400" >
            Upload de PDF para teste ATS • Relatório completo e exportação no passe
                </p>
                </button>

                < nav className = "flex items-center gap-2" >
                    <button
                            type="button"
onClick = {() => setActiveTab('analyzer')}
className = {`rounded-full px-3.5 py-1.5 text-xs font-medium transition ${activeTab === 'analyzer'
        ? 'bg-slate-800 text-white'
        : 'text-slate-400 hover:bg-slate-800/60 hover:text-slate-200'
    }`}
                        >
    Análise
    </button>
    < button
type = "button"
onClick = {() => setActiveTab('how-it-works')}
className = {`rounded-full px-3.5 py-1.5 text-xs font-medium transition ${activeTab === 'how-it-works'
        ? 'bg-slate-800 text-white'
        : 'text-slate-400 hover:bg-slate-800/60 hover:text-slate-200'
    }`}
                        >
    Como funciona
        </button>
        </nav>

        < div className = "flex items-center gap-3" >
        { access?.hasActivePass && (
                <span className="rounded-full bg-emerald-500/15 px-3 py-1.5 text-xs font-medium text-emerald-300" >
                    Passe ativo{ formattedExpiry ? ` até ${formattedExpiry}` : '' }
</span>
                        )}

{
    !idToken ? (
        <div className= "overflow-hidden rounded-full" >
        <GoogleLogin
                                    shape="pill"
    size = "large"
    text = "signin_with"
    onSuccess = {(credentialResponse) => {
        const token = credentialResponse.credential;
        if (!token) return;
        sessionStorage.setItem(TOKEN_STORAGE_KEY, token);
        setIdToken(token);
        setFeedback(null);
    }
}
onError = {() => setFeedback('Falha no login com o Google.')}
                                />
    </div>
                        ) : (
    <div className= "flex items-center gap-2 text-xs text-slate-300" >
    <span className="rounded-full bg-slate-800 px-3 py-1.5" >
    { access?.email ?? 'Conectado'}
</span>
    < button
type = "button"
onClick = { handleLogout }
className = "rounded-full border border-slate-700 px-3 py-1.5 hover:bg-slate-800"
    >
    Sair
    </button>
    </div>
                        )}
</div>
    </div>
    </header>

    < main className = "mx-auto flex min-h-[calc(100vh-89px)] w-full max-w-6xl items-center justify-center px-6 py-10" >
    { activeTab === 'how-it-works' ? (
        <HowItWorksView onBackToAnalyzer= {() => setActiveTab('analyzer')} />
                ) : (
    <div className= "grid w-full max-w-5xl items-start gap-6 lg:grid-cols-2" >
    <form
                            onSubmit={ handleAnalyze }
className = "space-y-4 rounded-2xl border border-slate-800 bg-[#0d172a] p-6"
    >
    <h2 className="text-center text-lg font-semibold" >
        Enviar currículo em PDF
            </h2>

            < div >
            <label className="block text-xs font-medium text-slate-300" >
                Currículo(PDF)
                </label>
                < label className = "mt-1.5 flex cursor-pointer flex-col items-center justify-center rounded-xl border border-dashed border-slate-700 bg-[#070d19] px-4 py-6 text-center hover:border-blue-500" >
                    <span className="text-sm font-medium text-slate-200" >
                    { resumeFile? resumeFile.name : 'Clique para selecionar o PDF'}
                        </span>
                        < span className = "mt-1 text-xs text-slate-400" >
                            {
                                resumeFile
                                ? `${(resumeFile.size / 1024).toFixed(0)} KB`
                                            : 'Apenas arquivos .pdf'}
</span>
    < input
type = "file"
accept = "application/pdf,.pdf"
onChange = { handleFileChange }
className = "hidden"
    />
    </label>
    </div>

    < div >
    <label className="block text-xs font-medium text-slate-300" >
        Descrição da vaga(mín. 30 caracteres)
            </label>
            < textarea
rows = { 5}
value = { jobDescription }
onChange = {(e) => setJobDescription(e.target.value)}
placeholder = "Cole aqui os requisitos da vaga para melhorar o score..."
className = "mt-1.5 w-full rounded-xl border border-slate-700 bg-[#070d19] p-3 text-sm text-slate-100 focus:border-blue-500 focus:outline-none"
    />
    </div>

    < button
type = "submit"
disabled = { analyzing || !resumeFile}
className = "w-full rounded-xl bg-blue-600 py-3 text-sm font-semibold text-white hover:bg-blue-500 disabled:opacity-50"
    >
{ analyzing? 'Analisando PDF...': 'Analisar' }
    </button>
    </form>

    < section className = "space-y-4 rounded-2xl border border-slate-800 bg-[#0d172a] p-6" >
        <div className="flex items-center justify-between gap-2" >
            <h2 className="text-lg font-semibold" > Resultado da análise </h2>
{
    analysis?.atsScore !== undefined && (
        <span className="rounded-full bg-blue-500/15 px-3 py-1 text-xs font-semibold text-blue-300" >
            Score ATS: { analysis.atsScore }/100
                </span>
                                )
}
</div>

    < p className = "rounded-xl border border-slate-800 bg-[#070d19] p-4 text-sm text-slate-300" >
    { analysis?.summaryPreview ??
        'Envie o PDF do seu currículo ao lado para ver a prévia.'}
</p>

    < div className = "relative overflow-hidden rounded-xl border border-slate-800 bg-[#070d19] p-5" >
        <div
                                    className={
    isUnlocked
        ? 'space-y-4'
        : 'pointer-events-none select-none space-y-4 blur-sm'
}
                                >
    <div>
    <h3 className="text-sm font-semibold text-slate-100" >
        Diagnóstico detalhado e reescrita ATS
            </h3>
            < p className = "mt-2 whitespace-pre-line text-sm text-slate-300" >
            { analysis?.fullReport ??
                'Relatório detalhado com gap de palavras-chave, reescrita orientada a impacto e preparação para exportação em PDF.'}
</p>
    </div>

{
    analysis && analysis.missingKeywords.length > 0 && (
        <div>
        <h4 className="text-xs font-semibold uppercase tracking-wide text-amber-300" >
            Palavras - chave ausentes
                </h4>
                < div className = "mt-2 flex flex-wrap gap-2" >
                {
                    analysis.missingKeywords.map((kw) => (
                        <span
                                                        key= { kw }
                                                        className = "rounded-full border border-amber-500/30 bg-amber-500/10 px-2.5 py-1 text-xs text-amber-200"
                        >
                        { kw }
                        </span>
                    ))
                }
                    </div>
                    </div>
                                    )
}

{
    analysis && analysis.matchedKeywords.length > 0 && (
        <div>
        <h4 className="text-xs font-semibold uppercase tracking-wide text-emerald-300" >
            Palavras - chave aderentes
                </h4>
                < div className = "mt-2 flex flex-wrap gap-2" >
                {
                    analysis.matchedKeywords.map((kw) => (
                        <span
                                                        key= { kw }
                                                        className = "rounded-full border border-emerald-500/30 bg-emerald-500/10 px-2.5 py-1 text-xs text-emerald-200"
                        >
                        { kw }
                        </span>
                    ))
                }
                    </div>
                    </div>
                                    )
}

{
    analysis && analysis.rewrittenBullets.length > 0 && (
        <div>
        <h4 className="text-xs font-semibold uppercase tracking-wide text-blue-300" >
            Bullets sugeridos para experiência
                </h4>
                < ul className = "mt-2 list-disc space-y-1.5 pl-5 text-sm text-slate-300" >
                {
                    analysis.rewrittenBullets.map((bullet, idx) => (
                        <li key= {`${idx}-${bullet.slice(0, 24)}`} >
                { bullet }
                    </li>
                                                ))
}
</ul>
    </div>
                                    )}

{
    analysis && analysis.risks.length > 0 && (
        <div>
        <h4 className="text-xs font-semibold uppercase tracking-wide text-rose-300" >
            Pontos de atenção na triagem
                </h4>
                < ul className = "mt-2 list-disc space-y-1.5 pl-5 text-sm text-slate-300" >
                {
                    analysis.risks.map((risk, idx) => (
                        <li key= {`${idx}-${risk.slice(0, 24)}`} >
                { risk }
                    </li>
                                                ))
}
</ul>
    </div>
                                    )}
</div>

{
    !isUnlocked && (
        <div className="mt-4 flex flex-col items-center justify-center gap-3 rounded-xl border border-amber-500/30 bg-amber-500/10 p-5 text-center" >
            <p className="text-xs text-amber-200 sm:text-sm" >
                Relatório completo bloqueado.Ative o passe de 15 ou 30 dias
                                            para liberar todas as seções e baixar o PDF.
                                        </p>
        < button
    type = "button"
    onClick = { handleUnlockClick }
    className = "mx-auto rounded-full bg-blue-600 px-6 py-2.5 text-xs font-semibold text-white hover:bg-blue-500 sm:text-sm"
        >
        Desbloquear acesso
            </button>
            </div>
                                )
}

{
    isUnlocked && analysis?.analysisId && (
        <div className="mt-4 flex justify-center" >
            <button
                                            type="button"
    disabled = { downloading }
    onClick = { handleDownloadPdf }
    className = "rounded-full bg-emerald-600 px-5 py-2.5 text-sm font-semibold text-white hover:bg-emerald-500 disabled:opacity-50"
        >
    { downloading? 'Baixando PDF...': 'Baixar currículo em PDF' }
        </button>
        </div>
                                )
}
</div>

{ feedback && <p className="text-sm text-amber-300" > { feedback } </p> }
</section>
    </div>
                )}
</main>

    < PixCheckoutModal
open = { checkoutOpen }
onClose = {() => setCheckoutOpen(false)}
idToken = { idToken }
analysisId = { analysis?.analysisId || undefined}
onUnlocked = {(expiresAt, planCode) => {
    setIsUnlocked(true);
    setAccess((prev) =>
        prev ? { ...prev, hasActivePass: true, expiresAt, planCode } : prev
    );
    setFeedback('Passe ativado! Relatório completo e PDF liberados.');
}}
            />
    </div>
    );
}