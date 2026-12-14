import { Fragment, type ReactNode } from 'react';

import { PRIVACY_NOTICE } from './privacyNotice';

const TOKEN = /(`[^`]+`|\*\*[^*]+\*\*|Fala\.BR)/g;

export const EXTERNAL_LINK_CLASS =
  'font-inter-medium text-primaryMy underline underline-offset-2 hover:no-underline focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-focus focus-visible:ring-offset-2 focus-visible:ring-offset-canvas';

export function renderInline(text: string): ReactNode {
  return text.split(TOKEN).map((part, index) => {
    if (part.startsWith('`') && part.endsWith('`')) {
      return (
        <code
          key={index}
          className='break-all rounded-sm bg-surface-selected px-1 text-[0.95em]'
        >
          {part.slice(1, -1)}
        </code>
      );
    }
    if (part.startsWith('**') && part.endsWith('**')) {
      return <strong key={index}>{part.slice(2, -2)}</strong>;
    }
    if (part === 'Fala.BR') {
      return (
        <a
          key={index}
          href={PRIVACY_NOTICE.falaBrUrl}
          target='_blank'
          rel='noopener noreferrer'
          className={EXTERNAL_LINK_CLASS}
        >
          Fala.BR
        </a>
      );
    }
    return <Fragment key={index}>{part}</Fragment>;
  });
}
