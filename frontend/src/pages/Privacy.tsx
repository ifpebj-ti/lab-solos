import { ArrowLeft } from 'lucide-react';
import { useContext, useEffect, useRef } from 'react';
import { Link } from 'react-router-dom';

import { ThemeSwitch } from '@/theme/ThemeSwitch';
import { ThemeContext } from '@/theme/themeContext';
import { EXTERNAL_LINK_CLASS } from './privacy/PrivacyInline';
import PrivacySectionView from './privacy/PrivacySectionView';
import { PRIVACY_NOTICE } from './privacy/privacyNotice';

function Privacy() {
  const headingRef = useRef<HTMLHeadingElement>(null);
  const themeContext = useContext(ThemeContext);

  useEffect(() => {
    headingRef.current?.focus();
  }, []);

  return (
    <main
      aria-labelledby='privacy-title'
      className='min-h-svh w-full bg-canvas px-4 py-8 text-clt-2 sm:px-6'
    >
      {themeContext ? <ThemeSwitch /> : null}
      <div className='mx-auto flex w-full max-w-3xl flex-col gap-6 rounded-xl border border-borderMy bg-surface p-5 shadow-lg sm:p-8'>
        <Link
          to='/'
          className='inline-flex min-h-11 w-fit items-center gap-2 rounded-md text-clt-2 focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-focus focus-visible:ring-offset-2 focus-visible:ring-offset-canvas'
        >
          <ArrowLeft aria-hidden='true' className='h-5 w-5' />
          Voltar ao início
        </Link>

        <header className='flex flex-col gap-2'>
          <h1
            id='privacy-title'
            ref={headingRef}
            tabIndex={-1}
            className='font-rajdhani-semibold text-3xl focus-visible:outline-hidden'
          >
            {PRIVACY_NOTICE.title}
          </h1>
          <p className='text-sm text-clt-1'>
            Versão {PRIVACY_NOTICE.version} · {PRIVACY_NOTICE.versionDate} ·
            Status: {PRIVACY_NOTICE.status}
          </p>
          <p
            role='note'
            className='rounded-md border border-borderMy bg-surface-selected p-3 text-sm text-clt-2'
          >
            {PRIVACY_NOTICE.disclaimer}
          </p>
          <p className='text-sm text-clt-1'>
            Fonte institucional dos canais:{' '}
            <a
              href={PRIVACY_NOTICE.sourceUrl}
              target='_blank'
              rel='noopener noreferrer'
              className={EXTERNAL_LINK_CLASS}
            >
              {PRIVACY_NOTICE.sourceLabel}
            </a>
            .
          </p>
        </header>

        <nav aria-label='Sumário'>
          <ol className='list-decimal space-y-1 pl-6 text-clt-1'>
            {PRIVACY_NOTICE.sections.map((section) => (
              <li key={section.id}>
                <a
                  href={`#${section.id}`}
                  className='inline-flex min-h-11 items-center text-primaryMy underline underline-offset-2 hover:no-underline focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-focus'
                >
                  {section.title.replace(/^\d+\.\s*/, '')}
                </a>
              </li>
            ))}
          </ol>
        </nav>

        {PRIVACY_NOTICE.sections.map((section) => (
          <PrivacySectionView key={section.id} section={section} />
        ))}
      </div>
    </main>
  );
}

export default Privacy;
