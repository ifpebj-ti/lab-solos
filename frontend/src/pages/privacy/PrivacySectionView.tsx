import type { PrivacySection } from './privacyNotice';
import { renderInline } from './PrivacyInline';

function PrivacySectionView({ section }: { section: PrivacySection }) {
  return (
    <section
      aria-labelledby={section.id}
      className='flex flex-col gap-3 scroll-mt-4'
    >
      <h2
        id={section.id}
        className='font-rajdhani-semibold text-2xl text-clt-2'
      >
        {section.title}
      </h2>
      {section.blocks.map((block, index) => {
        if (block.type === 'paragraph') {
          return (
            <p key={index} className='text-base text-clt-1'>
              {renderInline(block.text)}
            </p>
          );
        }
        if (block.type === 'list') {
          return (
            <ul key={index} className='list-disc space-y-1 pl-6 text-clt-1'>
              {block.items.map((item) => (
                <li key={item}>{renderInline(item)}</li>
              ))}
            </ul>
          );
        }
        return (
          <div
            key={index}
            role='region'
            aria-label={`Tabela: ${block.headers.join(', ')}`}
            tabIndex={0}
            className='w-full overflow-x-auto rounded-md border border-borderMy focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-focus focus-visible:ring-offset-2 focus-visible:ring-offset-canvas'
          >
            <table className='w-full min-w-[32rem] border-collapse text-left text-sm text-clt-1'>
              <thead className='bg-surface-selected text-clt-2'>
                <tr>
                  {block.headers.map((header) => (
                    <th
                      key={header}
                      scope='col'
                      className='px-3 py-2 font-inter-medium'
                    >
                      {header}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {block.rows.map((row) => (
                  <tr key={row[0]} className='border-t border-borderMy'>
                    {row.map((cell, cellIndex) =>
                      cellIndex === 0 ? (
                        <th
                          key={cell}
                          scope='row'
                          className='px-3 py-2 align-top font-inter-medium text-clt-2'
                        >
                          {renderInline(cell)}
                        </th>
                      ) : (
                        <td key={cell} className='px-3 py-2 align-top'>
                          {renderInline(cell)}
                        </td>
                      )
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        );
      })}
    </section>
  );
}

export default PrivacySectionView;
