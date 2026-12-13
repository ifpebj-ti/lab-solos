import { useState, useEffect, useRef } from 'react';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { toast } from '@/components/hooks/use-toast';
import { updateProduct } from '@/integration/Product';
import { OPERATION_IDS } from '@/errors/errorCatalog';
import { notifyError } from '@/errors/presentError';
import DateInput from '@/components/global/inputs/DateInput';
import {
  CIVIL_DATE_INPUT_MASK,
  formatCivilDate,
  isAbsentCivilDate,
  isCivilDate,
  parseCivilDateInput,
} from '@/function/date';
import { Loader2 } from 'lucide-react';

// Opções de status do produto
const statusOptions = [
  {
    value: 'Disponivel',
    label: 'Disponível',
  },
  {
    value: 'EmUso',
    label: 'Em Uso',
  },
  {
    value: 'Danificado',
    label: 'Danificado',
  },
  {
    value: 'Emprestado',
    label: 'Emprestado',
  },
  {
    value: 'Esgotado',
    label: 'Esgotado',
  },
  {
    value: 'Vencido',
    label: 'Vencido',
  },
  {
    value: 'Perdido',
    label: 'Perdido',
  },
];

const STATUS_OPTION_VALUES = new Set(statusOptions.map((option) => option.value));

interface Product {
  id: number;
  catmat?: string;
  nomeProduto?: string;
  quantidade?: number;
  quantidadeMinima?: number;
  fornecedor?: string | null;
  localizacaoProduto?: string;
  dataFabricacao?: string | null;
  dataValidade?: string | null;
  status?: string | number;
}

interface ProductEditModalProps {
  isOpen: boolean;
  onClose: () => void;
  product: Product;
  onSuccess?: () => void;
}

const EMPTY_FORM_DATA = {
  catmat: '',
  nomeProduto: '',
  quantidade: '',
  quantidadeMinima: '',
  fornecedor: '',
  localizacaoProduto: '',
  dataFabricacao: '',
  dataValidade: '',
  status: '',
};

type EditableField = keyof typeof EMPTY_FORM_DATA;
type ErrorField = EditableField | 'operations';
type FieldErrors = Partial<Record<ErrorField, string>>;
type ProductPatchOperation =
  | { op: 'replace'; path: string; value: string | number }
  | { op: 'remove'; path: string };

const toDateInputValue = (value?: string | null): string => {
  const civilDate = value?.split('T')[0] ?? '';
  if (!isCivilDate(civilDate) || isAbsentCivilDate(civilDate)) return '';
  return formatCivilDate(civilDate);
};

const buildDateOperation = (
  input: string,
  originalValue?: string | null,
  path = ''
): ProductPatchOperation[] => {
  const originalCivilDate = originalValue?.split('T')[0] ?? '';
  if (!input) {
    return originalCivilDate ? [{ op: 'remove', path }] : [];
  }

  const civilDate = parseCivilDateInput(input);
  if (!civilDate || civilDate === originalCivilDate) return [];
  return [{ op: 'replace', path, value: civilDate }];
};

const SERVER_FIELD_ALIASES: Readonly<Record<string, ErrorField>> = {
  operations: 'operations',
  catmat: 'catmat',
  nome: 'nomeProduto',
  nomeProduto: 'nomeProduto',
  quantidade: 'quantidade',
  minimo: 'quantidadeMinima',
  quantidadeMinima: 'quantidadeMinima',
  marca: 'fornecedor',
  fornecedor: 'fornecedor',
  localizacao: 'localizacaoProduto',
  localizacaoProduto: 'localizacaoProduto',
  dataFabricacao: 'dataFabricacao',
  dataValidade: 'dataValidade',
  status: 'status',
};

function buildProductPatch(
  formData: typeof EMPTY_FORM_DATA,
  product: Product
): ProductPatchOperation[] {
  const fields: Array<[string, string, string]> = [
    [formData.nomeProduto, product.nomeProduto || '', '/nomeProduto'],
    [formData.quantidade, product.quantidade?.toString() || '', '/quantidade'],
    [
      formData.quantidadeMinima,
      product.quantidadeMinima?.toString() || '',
      '/quantidadeMinima',
    ],
    [formData.fornecedor, product.fornecedor || '', '/fornecedor'],
    [
      formData.localizacaoProduto,
      product.localizacaoProduto || '',
      '/localizacaoProduto',
    ],
    [
      formData.status,
      typeof product.status === 'number'
        ? product.status.toString()
        : product.status || '',
      '/status',
    ],
  ];
  const numericPaths = new Set(['/quantidade', '/quantidadeMinima']);
  const removablePaths = new Set(['/fornecedor', '/dataFabricacao', '/dataValidade']);

  const fieldOperations = fields.flatMap<ProductPatchOperation>(([value, originalValue, path]) => {
    if (value === originalValue) return [];
    if (
      numericPaths.has(path) && value !== '' && originalValue !== '' &&
      Number(value) === Number(originalValue)
    ) return [];
    if (value === '' && removablePaths.has(path)) return [{ op: 'remove', path }];
    return [
      {
        op: 'replace' as const,
        path,
        value: numericPaths.has(path) ? Number(value) : value,
      },
    ];
  });

  return [
    ...fieldOperations.filter((operation) => operation.path !== '/status'),
    ...buildDateOperation(formData.dataFabricacao, product.dataFabricacao, '/dataFabricacao'),
    ...buildDateOperation(formData.dataValidade, product.dataValidade, '/dataValidade'),
    ...fieldOperations.filter((operation) => operation.path === '/status'),
  ];
}

function FieldError({ id, message }: { id: string; message?: string }) {
  if (!message) return null;

  return (
    <p id={id} role='alert' className='text-sm text-danger wrap-anywhere'>
      {message}
    </p>
  );
}

function fieldFeedbackProps(field: EditableField, errors: FieldErrors) {
  const message = errors[field];
  return {
    'aria-invalid': Boolean(message),
    'aria-describedby': message ? `${field}-error` : undefined,
    className: message ? 'border-danger' : undefined,
  };
}

export default function ProductEditModal({
  isOpen,
  onClose,
  product,
  onSuccess,
}: ProductEditModalProps) {
  const [isLoading, setIsLoading] = useState(false);
  const [isStatusOpen, setIsStatusOpen] = useState(false);
  // Fica verdadeiro até o fim do ciclo do evento: a lista pode fechar antes de
  // o Dialog tratar o mesmo Escape ou clique, e o modal não deve fechar junto.
  const statusListGuardRef = useRef(false);
  const [formData, setFormData] = useState(EMPTY_FORM_DATA);
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({});
  const baselineProduct = useRef<Product | null>(null);

  useEffect(() => {
    if (!isOpen) {
      baselineProduct.current = null;
      return;
    }
    if (baselineProduct.current?.id !== product.id) {
      baselineProduct.current = { ...product };
      setFormData({
        catmat: product.catmat || '',
        nomeProduto: product.nomeProduto || '',
        quantidade: product.quantidade?.toString() || '',
        quantidadeMinima: product.quantidadeMinima?.toString() || '',
        fornecedor: product.fornecedor || '',
        localizacaoProduto: product.localizacaoProduto || '',
        dataFabricacao: toDateInputValue(product.dataFabricacao),
        dataValidade: toDateInputValue(product.dataValidade),
        status:
          typeof product.status === 'number'
            ? product.status.toString()
            : product.status || '',
      });
      setFieldErrors({});
    }
  }, [product, isOpen]);

  const setFieldValue = (field: EditableField, value: string) => {
    setFormData((prev) => ({
      ...prev,
      [field]: value,
    }));
    setFieldErrors((prev) => {
      if (!prev[field] && !prev.operations) return prev;
      const next = { ...prev };
      delete next[field];
      delete next.operations;
      return next;
    });
  };

  const handleChange = (
    e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>
  ) => {
    const { name, value } = e.target;
    setFieldValue(name as EditableField, value);
  };

  const handleStatusChange = (value: string) => {
    // Dentro do <form>, o Radix Select espelha o valor num <select> nativo e
    // emite '' quando o status carregado (ex.: Solicitado, Indefinido ou numérico)
    // não tem opção. Só uma opção da lista altera o status; o original é mantido.
    if (!STATUS_OPTION_VALUES.has(value)) return;
    setFieldValue('status', value);
  };

  const validateFormData = (): FieldErrors => {
    const errors: FieldErrors = {};
    const quantidade = Number(formData.quantidade);
    const quantidadeMinima = Number(formData.quantidadeMinima);

    if (!formData.nomeProduto.trim()) {
      errors.nomeProduto = 'Informe o nome do produto.';
    }
    if (!formData.quantidade || !Number.isFinite(quantidade) || quantidade < 0) {
      errors.quantidade = 'Informe uma quantidade válida.';
    }
    if (
      !formData.quantidadeMinima ||
      !Number.isFinite(quantidadeMinima) ||
      quantidadeMinima < 0
    ) {
      errors.quantidadeMinima = 'Informe uma quantidade mínima válida.';
    }

    if (formData.dataFabricacao && !parseCivilDateInput(formData.dataFabricacao)) {
      errors.dataFabricacao = `Data de Fabricação inválida. Use ${CIVIL_DATE_INPUT_MASK}.`;
    }
    if (formData.dataValidade && !parseCivilDateInput(formData.dataValidade)) {
      errors.dataValidade = `Data de Validade inválida. Use ${CIVIL_DATE_INPUT_MASK}.`;
    }

    return errors;
  };

  const applyServerFieldErrors = (
    errors: ReturnType<typeof notifyError>['fieldErrors']
  ) => {
    const mapped: FieldErrors = {};
    for (const [sourceField, messages] of Object.entries(errors ?? {})) {
      const field = SERVER_FIELD_ALIASES[sourceField] ?? 'operations';
      const message = messages[0];
      if (field && message) mapped[field] = message;
    }
    if (Object.keys(mapped).length > 0) setFieldErrors(mapped);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (isLoading) return;

    const validationErrors = validateFormData();
    if (Object.keys(validationErrors).length > 0) {
      setFieldErrors(validationErrors);
      const firstField = Object.keys(validationErrors)[0];
      window.requestAnimationFrame(() => {
        document.getElementById(firstField)?.focus();
      });
      return;
    }

    setIsLoading(true);

    try {
      const operations = buildProductPatch(formData, baselineProduct.current ?? product);

      // Verificar se há alguma alteração
      if (operations.length === 0) {
        toast({
          title: 'Nenhuma alteração detectada',
          description: 'Não foram encontradas alterações para salvar.',
          variant: 'destructive',
        });
        return;
      }

      await updateProduct({
        id: product.id,
        operations,
      });

      toast({
        title: 'Produto atualizado',
        description: 'As informações do produto foram atualizadas com sucesso.',
      });

      onSuccess?.();
      onClose();
    } catch (error) {
      const presentation = notifyError(error, OPERATION_IDS.updateProduct);
      applyServerFieldErrors(presentation.fieldErrors);
    } finally {
      setIsLoading(false);
    }
  };

  const handleStatusOpenChange = (open: boolean) => {
    setIsStatusOpen(open);
    if (open) {
      statusListGuardRef.current = true;
    } else {
      setTimeout(() => {
        statusListGuardRef.current = false;
      }, 0);
    }
  };

  // Enquanto a lista de status está aberta, Escape e cliques fora só a fecham.
  const keepModalWhileStatusOpen = (event: Event) => {
    if (!statusListGuardRef.current) return;
    // preventDefault também impede o Select de tratar o mesmo evento, então a
    // lista é fechada aqui.
    event.preventDefault();
    setIsStatusOpen(false);
  };

  return (
    <Dialog open={isOpen} onOpenChange={onClose}>
      <DialogContent
        onEscapeKeyDown={keepModalWhileStatusOpen}
        onPointerDownOutside={keepModalWhileStatusOpen}
        onInteractOutside={keepModalWhileStatusOpen}
        className='max-h-[min(90vh,52rem)] w-[calc(100%-1rem)] max-w-2xl overflow-y-auto p-4 sm:w-[calc(100%-2rem)] sm:p-6'>
        <DialogHeader>
          <DialogTitle className='pr-8 text-xl font-rajdhani-medium leading-tight'>
            Editar Produto
          </DialogTitle>
          <DialogDescription>
            Atualize os dados do material. Os valores permanecem no formulário se o salvamento falhar.
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className='space-y-6'>
          <FieldError id='operations-error' message={fieldErrors.operations} />
          <div className='grid grid-cols-1 gap-4 sm:grid-cols-2'>
            <div className='min-w-0 space-y-2'>
              <FieldError id='catmat-error' message={fieldErrors.catmat} />
              <Label htmlFor='catmat'>CATMAT</Label>
              <Input
                id='catmat'
                name='catmat'
                value={formData.catmat}
                readOnly
                {...fieldFeedbackProps('catmat', fieldErrors)}
                placeholder='Código CATMAT'
              />
            </div>

            <div className='min-w-0 space-y-2'>
              <FieldError id='nomeProduto-error' message={fieldErrors.nomeProduto} />
              <Label htmlFor='nomeProduto'>Nome do Produto</Label>
              <Input
                id='nomeProduto'
                name='nomeProduto'
                value={formData.nomeProduto}
                onChange={handleChange}
                {...fieldFeedbackProps('nomeProduto', fieldErrors)}
                placeholder='Nome do produto'
                required
              />
            </div>
          </div>

          <div className='grid grid-cols-1 gap-4 sm:grid-cols-2'>
            <div className='min-w-0 space-y-2'>
              <FieldError id='quantidade-error' message={fieldErrors.quantidade} />
              <Label htmlFor='quantidade'>Quantidade</Label>
              <Input
                id='quantidade'
                name='quantidade'
                type='number'
                step='0.01'
                value={formData.quantidade}
                onChange={handleChange}
                {...fieldFeedbackProps('quantidade', fieldErrors)}
                placeholder='Quantidade atual'
                required
              />
            </div>

            <div className='min-w-0 space-y-2'>
              <Label htmlFor='quantidadeMinima'>Quantidade Mínima</Label>
              <FieldError id='quantidadeMinima-error' message={fieldErrors.quantidadeMinima} />
              <Input
                id='quantidadeMinima'
                name='quantidadeMinima'
                type='number'
                step='0.01'
                value={formData.quantidadeMinima}
                onChange={handleChange}
                {...fieldFeedbackProps('quantidadeMinima', fieldErrors)}
                placeholder='Quantidade mínima'
                required
              />
            </div>
          </div>

          <div className='min-w-0 space-y-2'>
            <FieldError id='fornecedor-error' message={fieldErrors.fornecedor} />
            <Label htmlFor='fornecedor'>Marca</Label>
            <Input
              id='fornecedor'
              name='fornecedor'
              value={formData.fornecedor}
              onChange={handleChange}
              {...fieldFeedbackProps('fornecedor', fieldErrors)}
              placeholder='Nome da marca'
            />
          </div>

          <div className='min-w-0 space-y-2'>
            <Label htmlFor='localizacaoProduto'>Localização</Label>
            <FieldError id='localizacaoProduto-error' message={fieldErrors.localizacaoProduto} />
            <Input
              id='localizacaoProduto'
              name='localizacaoProduto'
              value={formData.localizacaoProduto}
              onChange={handleChange}
              {...fieldFeedbackProps('localizacaoProduto', fieldErrors)}
              placeholder='Localização do produto no estoque'
            />
          </div>

          <div className='grid grid-cols-1 gap-4 sm:grid-cols-2'>
            <div className='min-w-0 space-y-2'>
              <DateInput
                nome='Data de Fabricação'
                name='dataFabricacao'
                value={formData.dataFabricacao}
                onChange={(value) => setFieldValue('dataFabricacao', value)}
                error={fieldErrors.dataFabricacao}
              />
            </div>

            <div className='min-w-0 space-y-2'>
              <DateInput
                nome='Data de Validade'
                name='dataValidade'
                value={formData.dataValidade}
                onChange={(value) => setFieldValue('dataValidade', value)}
                error={fieldErrors.dataValidade}
              />
            </div>
          </div>

          <div className='min-w-0 space-y-2'>
            <FieldError id='status-error' message={fieldErrors.status} />
            <Label htmlFor='status'>Status</Label>
            <Select
              value={formData.status}
              onValueChange={handleStatusChange}
              open={isStatusOpen}
              onOpenChange={handleStatusOpenChange}
            >
              <SelectTrigger
                id='status'
                {...fieldFeedbackProps('status', fieldErrors)}
              >
                <SelectValue placeholder='Selecione o status' />
              </SelectTrigger>
              <SelectContent>
                {statusOptions.map((option) => (
                  <SelectItem
                    key={option.value}
                    value={option.value}
                    disabled={isLoading}
                  >
                    <div className='flex flex-col'>
                      <span>{option.label}</span>
                    </div>
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className='flex flex-col-reverse gap-3 border-t border-borderMy pt-4 sm:flex-row sm:justify-end'>
            <Button
              type='button'
              variant='outline'
              onClick={onClose}
              disabled={isLoading}
              className='min-h-11 w-full sm:w-auto'
            >
              Cancelar
            </Button>
            <Button type='submit' disabled={isLoading} className='min-h-11 w-full sm:w-auto'>
              {isLoading && <Loader2 className='mr-2 h-4 w-4 animate-spin' />}
              {isLoading ? 'Salvando...' : 'Salvar Alterações'}
            </Button>
          </div>
        </form>
      </DialogContent>
    </Dialog>
  );
}
