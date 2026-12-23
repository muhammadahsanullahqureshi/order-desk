import { useState } from 'react'
import { money, useApi, type CategorySales } from './api'

export function Sales() {
  const [year, setYear] = useState('2025')
  const { data, error, loading } = useApi<CategorySales[]>(`/api/reports/sales?from=${year}-01-01&to=${year}-12-31`)
  const highest = Math.max(...(data ?? []).map((s) => s.revenue))
  return (
    <>
      <h1>Sales by category</h1>
      <form>
        <label>Year
          <select value={year} onChange={(e) => setYear(e.target.value)}><option>2025</option><option>2024</option></select>
        </label>
      </form>
      {error && <p role="alert">{error}</p>}
      {data?.length === 0 && <p>No sales in {year}.</p>}
      {data && data.length > 0 && (
        <div className="scroll" aria-busy={loading}>
          <table>
            <thead><tr><th>Category</th><th className="number">Units</th><th className="number">Revenue</th><th className="bar"><span className="hidden">Share of the highest</span></th></tr></thead>
            <tbody>
              {data.map((s) => (
                <tr key={s.category}>
                  <td>{s.category}</td>
                  <td className="number">{s.units.toLocaleString('en-US')}</td>
                  <td className="number">{money(s.revenue)}</td>
                  <td className="bar"><div style={{ width: `${(s.revenue / highest) * 100}%` }} /></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <p className="note">Cancelled orders are not counted.</p>
    </>
  )
}
