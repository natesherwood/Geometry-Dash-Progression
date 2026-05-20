import { render, screen, fireEvent } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { RecCard } from './RecCard'
import type { ActiveRec } from '@/lib/types'

const baseRec: ActiveRec = {
  id: 1,
  slot: 'comfort',
  confidence: 'plausible',
  gdLevelId: 12345,
  levelName: 'Test Level',
  reasoning: 'A short coach explanation.',
  generatedAt: '2026-01-01T00:00:00Z',
  fromCache: false,
}


describe('RecCard', () => {
  it('renders slot, confidence label, name, and reasoning', () => {
    render(<RecCard rec={baseRec} onComplete={vi.fn()} onAttempt={vi.fn()} onDismiss={vi.fn()} />)
    expect(screen.getByText(/comfort/i)).toBeInTheDocument()
    expect(screen.getByText(/Plausible/)).toBeInTheDocument()
    expect(screen.getByText('Test Level')).toBeInTheDocument()
    expect(screen.getByText(/A short coach explanation/)).toBeInTheDocument()
  })

  it('fires onComplete when "beat" is clicked', () => {
    const onComplete = vi.fn()
    render(<RecCard rec={baseRec} onComplete={onComplete} onAttempt={vi.fn()} onDismiss={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: /beat/i }))
    expect(onComplete).toHaveBeenCalledTimes(1)
  })

  it('fires onDismiss when "skip" is clicked', () => {
    const onDismiss = vi.fn()
    render(<RecCard rec={baseRec} onComplete={vi.fn()} onAttempt={vi.fn()} onDismiss={onDismiss} />)
    fireEvent.click(screen.getByRole('button', { name: /skip/i }))
    expect(onDismiss).toHaveBeenCalledTimes(1)
  })

  it('opens the attempt slider and passes percent to onAttempt', () => {
    const onAttempt = vi.fn()
    render(<RecCard rec={baseRec} onComplete={vi.fn()} onAttempt={onAttempt} onDismiss={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: /tried/i }))
    // Slider appears; default percent = 50.
    expect(screen.getByText(/best so far:/i)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: /save 50%/i }))
    expect(onAttempt).toHaveBeenCalledWith(50)
  })
})
