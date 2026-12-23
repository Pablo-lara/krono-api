import React, { useEffect, useState } from 'react';
import {
    createPixCheckout,
    fetchAnalysisStatus,
    fetchMyAccess,
} from '../services/kronoApi';
import type { CheckoutResponse, PlanCode } from '../services/kronoApi';

interface Props {
    open: boolean;
    onClose: () => void;
    idToken: string | null;
    analysisId?: string;
    onUnlocked: (expiresAt: string | null, planCode: string | null) => void;
}

export const PixCheckoutModal: React.FC<Props> = ({
    open,
    onClose,
    idToken,
    analysisId,
    onUnlocked,
}) => {
    const [planCode, setPlanCode] = useState<PlanCode>('pass_15d');
    const [name, setName] = useState('');
    const [cpfCnpj, setCpfCnpj] = useState('');
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [pixData, setPixData] = useState<CheckoutResponse | null>(null);
    const [copied, setCopied] = useState(false);

    useEffect(() => {
        if (!open || !pixData || !idToken) return;

        const interval = window.setInterval(async () => {
            try {
                if (analysisId) {
                    const status = await fetchAnalysisStatus(idToken, analysisId);
                    if (status.isUnlocked) {
                        window.clearInterval(interval);
                        onUnlocked(status.expiresAt, pixData.planCode);
                        onClose();
                    }
                } else {
                    const access = await fetchMyAccess(idToken);
                    if (access.hasActivePass) {
                        window.clearInterval(interval);
                        onUnlocked(access.expiresAt, access.planCode);
                        onClose();
                    }
                }
            } catch {
                // mantém tentando durante a janela de polling
            }
        }, 4000);

        return () => window.clearInterval(interval);
    }, [open, pixData, idToken, analysisId, onUnlocked, onClose]);

    if (!open) return null;

    async function handleGeneratePix(e: React.FormEvent) {
        e.preventDefault();
        if (!idToken) {
            setError('Faça login com o Google antes de gerar o Pix.');
            return;
        }

        setLoading(true);
        setError(null);
        try {
            const result = await createPixCheckout(idToken, {
                analysisId,
                planCode,
                name,
                cpfCnpj,
            });
            setPixData(result);
        } catch (err) {
            setError(err instanceof Error ? err.message : 'Erro ao gerar Pix.');
        } finally {
            setLoading(false);
        }
    }

    async function handleCopy() {
        if (!pixData?.pixPayload) return;
        await navigator.clipboard.writeText(pixData.pixPayload);
        setCopied(true);
        window.setTimeout(() => setCopied(false), 2000);
    }

    return (
        <div className= "fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4" >
        <div className="w-full max-w-md rounded-xl bg-white p-6 text-slate-900 shadow-xl" >
            <div className="flex items-center justify-between" >
                <h2 className="text-lg font-semibold" > Desbloquear acesso Krono </h2>
                    < button
    type = "button"
    onClick = { onClose }
    className = "text-sm text-slate-500 hover:text-slate-800"
        >
        Fechar
        </button>
        </div>

    {
        !pixData ? (
            <form onSubmit= { handleGeneratePix } className = "mt-4 space-y-4" >
                <div className="grid grid-cols-2 gap-3" >
                    <button
                type="button"
        onClick = {() => setPlanCode('pass_15d')}
className = {`rounded-lg border p-3 text-left ${planCode === 'pass_15d'
        ? 'border-blue-600 bg-blue-50'
        : 'border-slate-200'
    }`}
              >
    <div className="font-semibold" > 15 dias </div>
        < div className = "text-sm text-slate-600" > R$ 20, 90 </div>
            </button>

            < button
type = "button"
onClick = {() => setPlanCode('pass_30d')}
className = {`rounded-lg border p-3 text-left ${planCode === 'pass_30d'
        ? 'border-blue-600 bg-blue-50'
        : 'border-slate-200'
    }`}
              >
    <div className="font-semibold" > 30 dias </div>
        < div className = "text-sm text-slate-600" > R$ 34, 90 </div>
            </button>
            </div>

            < div >
            <label className="block text-xs font-medium text-slate-600" >
                Nome completo
                    </label>
                    < input
required
value = { name }
onChange = {(e) => setName(e.target.value)}
className = "mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
placeholder = "Seu nome"
    />
    </div>

    < div >
    <label className="block text-xs font-medium text-slate-600" > CPF </label>
        < input
required
value = { cpfCnpj }
onChange = {(e) => setCpfCnpj(e.target.value)}
className = "mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
placeholder = "000.000.000-00"
    />
    </div>

{ error && <p className="text-sm text-red-600" > { error } </p> }

<button
              type="submit"
disabled = { loading }
className = "w-full rounded-lg bg-blue-600 py-2.5 text-sm font-medium text-white hover:bg-blue-700 disabled:opacity-50"
    >
{ loading? 'Gerando Pix...': 'Gerar QR Code Pix' }
    </button>
    </form>
        ) : (
    <div className= "mt-4 space-y-4 text-center" >
    <p className="text-sm text-slate-600" >
        Pague < strong > R$ { pixData.amount.toFixed(2).replace('.', ',') } </strong> no
Pix.A liberação acontece automaticamente.
            </p>

{
    pixData.pixEncodedImageBase64 && (
        <img
                src={ `data:image/png;base64,${pixData.pixEncodedImageBase64}` }
    alt = "QR Code Pix"
    className = "mx-auto h-48 w-48 rounded-lg border p-2"
        />
            )
}

{
    pixData.pixPayload && (
        <div className="space-y-2 text-left" >
            <textarea
                  readOnly
    rows = { 3}
    value = { pixData.pixPayload }
    className = "w-full rounded-lg border border-slate-300 bg-slate-50 p-2 text-xs"
        />
        <button
                  type="button"
    onClick = { handleCopy }
    className = "w-full rounded-lg border border-slate-300 py-2 text-sm font-medium hover:bg-slate-50"
        >
    { copied? 'Código copiado!': 'Copiar Pix copia-e-cola' }
        </button>
        </div>
            )
}

<p className="text-xs text-slate-500" >
    Aguardando confirmação do pagamento...
</p>
    </div>
        )}
</div>
    </div>
  );
};